using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Infrastructure;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.AlertManagement.Application;

/// <summary>A worker acting on the reports they submitted in their store; <paramref name="Owner"/> is the store owner.</summary>
public sealed record WorkerReportActor(UserId Owner, string StoreId, string WorkerUserId);

/// <summary>
///     Direct signed upload of one photo. POST the file to <see cref="Url"/> as multipart/form-data with a <c>file</c> part and
///     every entry of <see cref="Fields"/> as a form field, unchanged. Then register <see cref="PublicId"/> as <c>providerId</c>.
/// </summary>
/// <param name="Folder">Folder of the report's photos (informative: it is already part of <see cref="PublicId"/>).</param>
/// <param name="PublicId">Provider id the signature is bound to; the upload is refused under any other id.</param>
/// <param name="MaxBytes">Size limit, enforced by the client before uploading and again on registration.</param>
/// <param name="RemainingPhotos">Photos the report can still take.</param>
/// <param name="ExpiresAtUtc">The provider refuses the signature after this instant; ask for a new one.</param>
public sealed record ReportPhotoUploadResource(string Url, IReadOnlyDictionary<string, string> Fields, string Signature, long Timestamp,
    string ApiKey, string Folder, string PublicId, string AllowedFormats, long MaxBytes, int MaxPhotos, int RemainingPhotos,
    DateTime ExpiresAtUtc);

/// <param name="Created">False when the same providerId had already been registered (nothing changed).</param>
public sealed record ReportPhotoRegistration(ReportPhotoResource Photo, string ReportId, string AlertId, bool Created);

/// <summary>The report already holds the maximum number of photos (409).</summary>
public sealed class ReportPhotoLimitReachedException()
    : Exception($"The report already has the maximum of {ReportPhotoRules.MaxPhotosPerReport} photos."), ICodedError
{
    public string ErrorCode => ErrorCodes.PhotoLimitReached;
}

/// <summary>The incident was resolved longer ago than the attach window (409).</summary>
public sealed class ReportPhotoWindowClosedException()
    : Exception("The incident was resolved and no longer accepts photos."), ICodedError
{
    public string ErrorCode => ErrorCodes.PhotoWindowClosed;
}

/// <summary>The stored file is larger than the limit (413).</summary>
public sealed class ReportPhotoTooLargeException()
    : Exception($"The photo exceeds the maximum size of {ReportPhotoRules.MaxBytes / (1024 * 1024)} MB."), ICodedError
{
    public string ErrorCode => ErrorCodes.PayloadTooLarge;
}

/// <summary>No storage provider is configured (503).</summary>
public sealed class ReportPhotoStorageUnavailableException()
    : Exception("Photo storage is not configured on this server."), ICodedError
{
    public string ErrorCode => ErrorCodes.ServiceUnavailable;
}

/// <summary>Too many upload signatures for one report in a short time (429).</summary>
public sealed class ReportPhotoSignaturesThrottledException(int retryAfterSeconds)
    : Exception("Too many photo upload requests for this report. Try again later."), ICodedError
{
    public int RetryAfterSeconds { get; } = retryAfterSeconds;
    public string ErrorCode => ErrorCodes.RateLimited;
}

/// <summary>
///     Photos of anomaly reports. The report never waits for them: it is created (and the manager alerted) first, then the phone
///     asks for an upload signature per photo, uploads the file straight to the provider and registers it. Registration checks
///     with the provider that the file exists under the id issued for that report, and takes format, size and dimensions from
///     the provider, never from the client.
/// </summary>
public sealed class ReportPhotoService(IReportPhotoRepository photos, IAlertRepository alerts, IReportPhotoStorage storage,
    IAlertNotificationPort realtime, IOptions<ReportPhotoSettings> settings, ILogger<ReportPhotoService> logger)
{
    private ReportPhotoSettings Settings => settings.Value;

    public async Task<ReportPhotoUploadResource> RequestUpload(WorkerReportActor actor, string reportId, CancellationToken ct)
    {
        if (!storage.IsEnabled) throw new ReportPhotoStorageUnavailableException();
        var now = DateTime.UtcNow;
        var report = await OwnReport(actor, reportId, ct);
        var alert = await alerts.FindById(report.AlertId, ct) ?? throw new HierarchyNotFoundException();
        if (!alert.AcceptsPhotos(now, Settings.AttachWindow)) throw new ReportPhotoWindowClosedException();
        var count = await photos.PhotoCount(report.Id, ct);
        if (count >= ReportPhotoRules.MaxPhotosPerReport) throw new ReportPhotoLimitReachedException();
        if (await photos.SignaturesIssuedSince(report.Id, now - ReportPhotoRules.SignatureWindow, ct) >= ReportPhotoRules.MaxSignaturesPerWindow)
            throw new ReportPhotoSignaturesThrottledException((int)TimeSpan.FromMinutes(15).TotalSeconds);
        var upload = ReportPhotoUpload.Issue(report, actor.WorkerUserId, now);
        var ticket = storage.SignUpload(upload.ProviderId, now);
        photos.Add(upload);
        await photos.Save(ct);
        return new(ticket.Url, ticket.Fields, ticket.Signature, ticket.Timestamp, ticket.ApiKey, ReportPhotoRules.Folder(report.StoreId, report.Id),
            upload.ProviderId, string.Join(",", ReportPhotoRules.AllowedFormats), ReportPhotoRules.MaxBytes, ReportPhotoRules.MaxPhotosPerReport,
            ReportPhotoRules.MaxPhotosPerReport - count, ticket.ExpiresAtUtc);
    }

    public async Task<ReportPhotoRegistration> Register(WorkerReportActor actor, string reportId, string? providerId, CancellationToken ct)
    {
        providerId = providerId?.Trim();
        if (string.IsNullOrEmpty(providerId) || providerId.Length > 255) throw new ArgumentException("providerId is required.");
        if (!storage.IsEnabled) throw new ReportPhotoStorageUnavailableException();
        var report = await OwnReport(actor, reportId, ct);
        var now = DateTime.UtcNow;
        if (await photos.PhotoByProviderId(report.Id, providerId, ct) is { } registered)
            return new(AlertService.PhotoResource(registered, storage, now), report.Id, report.AlertId, false);

        var upload = await photos.Upload(providerId, ct);
        if (upload == null || upload.ReportId != report.Id || !FileStorageFolders.Contains(ReportPhotoRules.Folder(report.StoreId, report.Id), providerId))
            throw new ArgumentException("providerId was not issued for this report. Request an upload signature for the report first.");
        var stored = await storage.Find(providerId, ct)
                     ?? throw new ArgumentException("No uploaded file was found under providerId. Upload the file before registering it.");
        if (!ReportPhotoRules.IsAllowedFormat(stored.Format))
            throw new ArgumentException("The uploaded file must be a JPEG, PNG or WebP image.");
        if (stored.SizeBytes <= 0 || stored.SizeBytes > ReportPhotoRules.MaxBytes) throw new ReportPhotoTooLargeException();

        var (alert, photo, created) = await photos.WithReportLock(report.Id, async () =>
        {
            // A parallel registration of the same file may have won while the provider was queried.
            if (await photos.PhotoByProviderId(report.Id, providerId, ct) is { } raced) return ((Alert?)null, raced, false);
            var (tracked, _) = await alerts.FindForUpdate(actor.Owner, report.AlertId, ct) ?? throw new HierarchyNotFoundException();
            if (!tracked.AcceptsPhotos(now, Settings.AttachWindow)) throw new ReportPhotoWindowClosedException();
            if (await photos.PhotoCount(report.Id, ct) >= ReportPhotoRules.MaxPhotosPerReport) throw new ReportPhotoLimitReachedException();
            var added = ReportPhoto.Register(report, stored.ProviderId, stored.Format, stored.SizeBytes, stored.Width, stored.Height,
                actor.WorkerUserId, now);
            photos.Add(added);
            upload.MarkRegistered(now);
            tracked.RecordPhotoAdded(now);
            await photos.Save(ct);
            return (tracked, added, true);
        }, ct);

        if (alert != null)
            await AlertRealtime.PublishUpdated(realtime, logger, report.StoreId, AlertService.ToResource(alert, storage), ct);
        return new(AlertService.PhotoResource(photo, storage, now), report.Id, report.AlertId, created);
    }

    /// <summary>The report, when it belongs to the worker's store and the worker submitted it; 404 otherwise.</summary>
    private async Task<ManualReportRecord> OwnReport(WorkerReportActor actor, string reportId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reportId) || reportId.Length > 40) throw new HierarchyNotFoundException();
        var report = await photos.Report(actor.StoreId, reportId.Trim(), ct);
        return report != null && report.SubmittedByUserId == actor.WorkerUserId ? report : throw new HierarchyNotFoundException();
    }
}

/// <summary>Deletes files whose upload signature was never registered, and photos past the retention period.</summary>
public sealed class ReportPhotoMaintenance(IReportPhotoRepository photos, IReportPhotoStorage storage, IOptions<ReportPhotoSettings> settings,
    ILogger<ReportPhotoMaintenance> logger)
{
    private const int BatchSize = 100;

    /// <returns>Unregistered uploads and expired photos removed.</returns>
    public async Task<(int Uploads, int Photos)> Run(DateTime nowUtc, CancellationToken ct)
    {
        if (!storage.IsEnabled) return (0, 0);
        var grace = TimeSpan.FromMinutes(Math.Max(61, settings.Value.UnregisteredUploadGraceMinutes));
        var uploads = 0;
        foreach (var upload in await photos.UnregisteredUploads(nowUtc - grace, BatchSize, ct))
        {
            if (!await TryDelete(upload.ProviderId, ct)) continue;
            photos.Remove(upload);
            uploads++;
        }
        var expired = 0;
        if (settings.Value.RetentionDays > 0)
        {
            foreach (var photo in await photos.PhotosResolvedBefore(nowUtc.AddDays(-settings.Value.RetentionDays), BatchSize, ct))
            {
                if (!await TryDelete(photo.ProviderId, ct)) continue;
                photos.Remove(photo);
                expired++;
            }
        }
        if (uploads + expired > 0) await photos.Save(ct);
        return (uploads, expired);
    }

    private async Task<bool> TryDelete(string providerId, CancellationToken ct)
    {
        try { return await storage.Delete(providerId, ct); }
        catch (ReportPhotoStorageException ex)
        {
            logger.LogWarning(ex, "[ReportPhotos] Could not delete {ProviderId}; retrying on the next sweep", providerId);
            return false;
        }
    }
}

public sealed class ReportPhotoMaintenanceJob(IServiceScopeFactory scopes, IOptions<ReportPhotoSettings> settings,
    ILogger<ReportPhotoMaintenanceJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Value.MaintenanceEnabled) return;
        var interval = TimeSpan.FromMinutes(Math.Clamp(settings.Value.MaintenanceIntervalMinutes, 1, 24 * 60));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(interval, stoppingToken); }
            catch (OperationCanceledException) { return; }
            try
            {
                using var scope = scopes.CreateScope();
                var (uploads, photos) = await scope.ServiceProvider.GetRequiredService<ReportPhotoMaintenance>().Run(DateTime.UtcNow, stoppingToken);
                if (uploads + photos > 0)
                    logger.LogInformation("[ReportPhotos] Removed {Uploads} unregistered uploads and {Photos} expired photos", uploads, photos);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "[ReportPhotos] Maintenance sweep failed");
            }
        }
    }
}
