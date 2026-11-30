using System.Globalization;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Repositories;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Application;

public sealed record RegisterCertificateCommand(UserId Actor, string StoreId, string EquipmentId, string TechnicianName, string CertificationNumber,
    string? WorkDescription, DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt, string? DocumentFileUrl);
/// <param name="Document">Certificate file already validated by <c>CertificateDocumentPolicy</c>.</param>
/// <param name="Format">pdf, jpg, png or webp.</param>
public sealed record RegisterCertificateWithDocumentCommand(RegisterCertificateCommand Certificate, Stream Document, string Format);
public sealed record ListCertificatesQuery(UserId Actor, string StoreId, string EquipmentId);

public sealed record StoredCertificateDocument(string Url, string ProviderId, string Folder);

/// <summary>Outbound port: stores certificate files and returns their public URL.</summary>
public interface ICertificateDocumentStore
{
    Task<StoredCertificateDocument> Save(string storeId, string equipmentId, Stream content, string format, CancellationToken ct);
    Task Discard(StoredCertificateDocument document);
}
public sealed record GetCertificateExpirationsQuery(UserId Actor, string StoreId, int WithinDays);

/// <param name="Urgency">VALID, EXPIRES_WITHIN_30_DAYS, EXPIRES_WITHIN_15_DAYS or EXPIRED.</param>
public sealed record MaintenanceCertificateResource(string Id, string StoreId, string EquipmentId, string EquipmentName, string AreaName,
    string TechnicianName, string CertificationNumber, string? WorkDescription, DateTime IssuedAtUtc, DateTime ExpiresAtUtc,
    string? DocumentFileUrl, string Urgency, int DaysUntilExpiry, DateTime RegisteredAtUtc);

public sealed record UncertifiedEquipmentResource(string EquipmentId, string Name, string AreaName);
/// <param name="Items">Latest certificate of each equipment that expires within the window (or already expired), soonest first.</param>
public sealed record CertificateExpirationsResource(string StoreId, DateTime GeneratedAtUtc, int WithinDays,
    IReadOnlyList<MaintenanceCertificateResource> Items, IReadOnlyList<UncertifiedEquipmentResource> EquipmentWithoutCertificate);

/// <summary>The certificate number is already registered for the equipment.</summary>
public sealed class CertificateConflictException(string message) : Exception(message);

/// <summary>Maintenance certificates issued by technicians and their expirations.</summary>
public sealed class MaintenanceCertificateService(IStoreAccessFacade stores, IMaintenanceCertificateRepository repository,
    ICertificateDocumentStore? documents = null)
{
    /// <summary>
    ///     Registers a certificate together with its file: the fields are validated before anything is uploaded, and the
    ///     stored file's URL becomes the certificate's documentFileUrl.
    /// </summary>
    public async Task<MaintenanceCertificateResource> Handle(RegisterCertificateWithDocumentCommand command, CancellationToken ct)
    {
        if (documents == null) throw new InvalidOperationException("Certificate file storage is not configured.");
        var c = command.Certificate;
        var equipment = await stores.RequireEquipmentInStore(c.Actor, c.StoreId, c.EquipmentId, ct);
        var probe = EquipmentMaintenanceCertificate.Register(c.StoreId, equipment.EquipmentId, c.TechnicianName, c.CertificationNumber,
            c.WorkDescription, c.IssuedAt.UtcDateTime, c.ExpiresAt.UtcDateTime, null, c.Actor.Value, DateTime.UtcNow);
        if (await repository.CertificateNumberExists(equipment.EquipmentId, probe.CertificationNumber, ct))
            throw new CertificateConflictException("This certificate number is already registered for the equipment.");
        var stored = await documents.Save(c.StoreId, equipment.EquipmentId, command.Document, command.Format, ct);
        try
        {
            return await Handle(c with { DocumentFileUrl = stored.Url }, ct);
        }
        catch
        {
            await documents.Discard(stored);
            throw;
        }
    }

    public async Task<MaintenanceCertificateResource> Handle(RegisterCertificateCommand command, CancellationToken ct)
    {
        var equipment = await stores.RequireEquipmentInStore(command.Actor, command.StoreId, command.EquipmentId, ct);
        var now = DateTime.UtcNow;
        var certificate = EquipmentMaintenanceCertificate.Register(command.StoreId, equipment.EquipmentId, command.TechnicianName,
            command.CertificationNumber, command.WorkDescription, command.IssuedAt.UtcDateTime, command.ExpiresAt.UtcDateTime,
            command.DocumentFileUrl, command.Actor.Value, now);
        if (await repository.CertificateNumberExists(equipment.EquipmentId, certificate.CertificationNumber, ct))
            throw new CertificateConflictException("This certificate number is already registered for the equipment.");
        repository.Add(certificate);
        await repository.Save(ct);
        return Resource(certificate, equipment, now);
    }

    public async Task<IReadOnlyList<MaintenanceCertificateResource>> Handle(ListCertificatesQuery query, CancellationToken ct)
    {
        var equipment = await stores.RequireEquipmentInStore(query.Actor, query.StoreId, query.EquipmentId, ct);
        var now = DateTime.UtcNow;
        return (await repository.Certificates(query.StoreId, ct, equipment.EquipmentId)).Select(c => Resource(c, equipment, now)).ToList();
    }

    public async Task<CertificateExpirationsResource> Handle(GetCertificateExpirationsQuery query, CancellationToken ct)
    {
        if (query.WithinDays is < 1 or > 90) throw new ArgumentException("withinDays must be between 1 and 90.");
        var equipmentList = await stores.ListEquipment(query.Actor, query.StoreId, ct);
        var now = DateTime.UtcNow;
        var latest = LatestPerEquipment(await repository.Certificates(query.StoreId, ct));
        var equipment = equipmentList.ToDictionary(e => e.EquipmentId);
        var expiring = latest.Values.Where(c => c.ExpiresAtUtc <= now.AddDays(query.WithinDays) && equipment.ContainsKey(c.EquipmentId))
            .OrderBy(c => c.ExpiresAtUtc).Select(c => Resource(c, equipment[c.EquipmentId], now)).ToList();
        var uncertified = equipmentList.Where(e => !latest.ContainsKey(e.EquipmentId))
            .Select(e => new UncertifiedEquipmentResource(e.EquipmentId, e.Name, e.AreaName)).ToList();
        return new(query.StoreId, now, query.WithinDays, expiring, uncertified);
    }

    /// <summary>Certificate with the latest expiry per equipment (a renewal supersedes the previous one).</summary>
    internal static Dictionary<string, EquipmentMaintenanceCertificate> LatestPerEquipment(IEnumerable<EquipmentMaintenanceCertificate> certificates) =>
        certificates.GroupBy(c => c.EquipmentId).ToDictionary(g => g.Key, g => g.MaxBy(c => c.ExpiresAtUtc)!);

    private static MaintenanceCertificateResource Resource(EquipmentMaintenanceCertificate c, EquipmentSnapshot? e, DateTime now) =>
        new(c.Id, c.StoreId, c.EquipmentId, e?.Name ?? c.EquipmentId, e?.AreaName ?? "", c.TechnicianName, c.CertificationNumber,
            c.WorkDescription, c.IssuedAtUtc, c.ExpiresAtUtc, c.DocumentFileUrl, c.UrgencyAt(now),
            (int)Math.Floor((c.ExpiresAtUtc - now).TotalDays), c.RegisteredAtUtc);
}

/// <summary>
///     Warns store managers about maintenance certificates expiring in 30 days, in 15 days and on expiry (once each).
///     Only the latest certificate of an equipment is considered, so a renewal silences the old one.
/// </summary>
public sealed class CertificateExpiryNotifier(IMaintenanceCertificateRepository repository, IStoreAccessFacade stores, IStoreManagerNotifier notifier,
    IWebhookEventPublisher webhooks, ILogger<CertificateExpiryNotifier> logger)
{
    public async Task<int> NotifyDue(DateTime nowUtc, CancellationToken ct)
    {
        var horizon = nowUtc.AddDays(EquipmentMaintenanceCertificate.NoticeThresholdsDays.Max());
        var candidates = await repository.CertificatesExpiringBefore(horizon, 500, ct);
        var sent = 0;
        foreach (var storeGroup in candidates.GroupBy(c => c.StoreId))
        {
            var latest = MaintenanceCertificateService.LatestPerEquipment(await repository.Certificates(storeGroup.Key, ct));
            var due = storeGroup.Where(c => latest.TryGetValue(c.EquipmentId, out var l) && l.Id == c.Id)
                .Select(c => (Certificate: c, Threshold: c.DueNotice(nowUtc))).Where(x => x.Threshold != null).ToList();
            if (due.Count == 0) continue;
            var storeName = await stores.StoreName(storeGroup.Key, ct) ?? storeGroup.Key;
            var lines = due.OrderBy(x => x.Certificate.ExpiresAtUtc).Select(x => x.Threshold == 0
                ? $"- Certificate {x.Certificate.CertificationNumber} ({x.Certificate.TechnicianName}) EXPIRED on {Date(x.Certificate.ExpiresAtUtc)}."
                : $"- Certificate {x.Certificate.CertificationNumber} ({x.Certificate.TechnicianName}) expires on {Date(x.Certificate.ExpiresAtUtc)}.").ToList();
            var body = $"Maintenance certificates of {storeName} need attention:\n\n" + string.Join('\n', lines)
                       + "\n\nSchedule the maintenance visit and register the new certificate in Electrolink.";
            var payload = new
            {
                Type = "CERTIFICATE_EXPIRATION", StoreId = storeGroup.Key,
                Certificates = due.Select(x => new { x.Certificate.Id, x.Certificate.EquipmentId, x.Certificate.CertificationNumber, x.Certificate.ExpiresAtUtc,
                    Urgency = x.Certificate.UrgencyAt(nowUtc) }).ToList()
            };
            if (!await notifier.Notify(storeGroup.Key, new StoreManagerNotice($"[Electrolink] Maintenance certificates expiring - {storeName}", body, "ComplianceNotice", payload), ct))
            {
                logger.LogWarning("[Maintenance] Expiry notice for store {StoreId} could not be delivered; will retry", storeGroup.Key);
                continue;
            }
            foreach (var (certificate, threshold) in due) certificate.RecordNotice(threshold!.Value);
            webhooks.Enqueue(WebhookEvents.CertificateExpiring, storeGroup.Key, new
            {
                storeId = storeGroup.Key, storeName,
                certificates = due.Select(x => new
                {
                    certificateId = x.Certificate.Id, equipmentId = x.Certificate.EquipmentId, certificationNumber = x.Certificate.CertificationNumber,
                    technicianName = x.Certificate.TechnicianName, expiresAtUtc = x.Certificate.ExpiresAtUtc, urgency = x.Certificate.UrgencyAt(nowUtc),
                    daysThreshold = x.Threshold
                }).ToList()
            });
            await repository.Save(ct);
            sent += due.Count;
        }
        return sent;
    }

    private static string Date(DateTime utc) => utc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
