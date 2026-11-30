using Hampcoders.Electrolink.API.Analytics.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.QueryServices;
using Hampcoders.Electrolink.API.Analytics.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Application.Auditing;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.Analytics.Application.Internal.CommandServices;

public interface IReportJobRepository
{
    void Add(ReportJob job);
    Task<ReportJob?> Find(string storeId, string jobId, CancellationToken ct);
    Task<ReportJob?> FindById(string jobId, CancellationToken ct);
    Task<List<ReportJob>> Active(string storeId, string kind, CancellationToken ct);
    Task<(List<ReportJob> Rows, int Total)> List(string storeId, string? kind, string? status, int skip, int take, CancellationToken ct);
    /// <summary>Moves the next due QUEUED job to PROCESSING (one attempt more) and returns its id; null when none is due.</summary>
    Task<string?> ClaimNext(DateTime nowUtc, CancellationToken ct);
    /// <summary>Puts jobs left PROCESSING by a stopped instance back in the queue.</summary>
    Task<int> RequeueInterrupted(DateTime nowUtc, CancellationToken ct);
    /// <summary>Drops unsaved changes of a failed generation so that only the job's failure is saved.</summary>
    void DiscardChanges();
    Task Save(CancellationToken ct);
}

/// <summary>Wakes the background worker as soon as a job is queued (it also polls).</summary>
public sealed class ReportJobSignal
{
    private readonly SemaphoreSlim _signal = new(0);
    public void Notify() { if (_signal.CurrentCount == 0) _signal.Release(); }
    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ct) => _signal.WaitAsync(timeout, ct);
}

public sealed record QueueEnergyReportCommand(UserId Actor, string StoreId, DateTime FromUtc, DateTime ToUtc, string Format);
public sealed record QueueOhsReportCommand(UserId Actor, string StoreId, DateTime FromUtc, DateTime ToUtc);
public sealed record GetReportJobQuery(UserId Actor, string StoreId, string JobId);
public sealed record ListReportJobsQuery(UserId Actor, string StoreId, string? Kind, string? Status, int Page, int PageSize);

/// <summary>A queued report request and, once COMPLETED, where to download the result.</summary>
/// <param name="Kind">ENERGY or OHS.</param>
/// <param name="Status">QUEUED, PROCESSING, COMPLETED or FAILED.</param>
/// <param name="Attempts">Generation attempts so far (at most 3).</param>
/// <param name="Message">What the client should tell the user about the current state.</param>
/// <param name="DownloadUrl">Relative URL of the file once COMPLETED; requires the same bearer token.</param>
public sealed record ReportJobResource(string JobId, string Kind, string StoreId, string Status, string Format, DateTime FromUtc, DateTime ToUtc,
    int Attempts, DateTime CreatedAtUtc, DateTime? StartedAtUtc, DateTime? CompletedAtUtc, DateTime? NextAttemptAtUtc, string? ReportId,
    string? DownloadUrl, string StatusUrl, string? Error, string Message);

/// <summary>Queues energy and OHS report generation and reports the progress of each request.</summary>
public sealed class ReportJobService(IStoreAccessFacade stores, IReportJobRepository repository, ReportJobSignal signal)
{
    public Task<(ReportJobResource Job, bool Created)> Handle(QueueEnergyReportCommand command, CancellationToken ct)
    {
        var format = (command.Format ?? "").Trim().ToLowerInvariant();
        if (!EnergyReportCommandService.Formats.Contains(format)) throw new ArgumentException("format must be csv or pdf.");
        if (command.FromUtc >= DateTime.UtcNow) throw new ArgumentException("from must be in the past.");
        return Queue(command.Actor, command.StoreId, ReportJobKind.Energy, format, command.FromUtc, command.ToUtc, ct);
    }

    public Task<(ReportJobResource Job, bool Created)> Handle(QueueOhsReportCommand command, CancellationToken ct)
    {
        if (command.ToUtc <= command.FromUtc || command.ToUtc - command.FromUtc > TimeSpan.FromDays(366))
            throw new ArgumentException("from must precede to; the period must not exceed 366 days.");
        return Queue(command.Actor, command.StoreId, ReportJobKind.Ohs, "pdf", command.FromUtc, command.ToUtc, ct);
    }

    public async Task<ReportJobResource> Handle(GetReportJobQuery query, CancellationToken ct)
    {
        await stores.RequireStore(query.Actor, query.StoreId, ct);
        if (string.IsNullOrWhiteSpace(query.JobId) || query.JobId.Length > 40) throw new HierarchyNotFoundException();
        return Resource(await repository.Find(query.StoreId, query.JobId, ct) ?? throw new HierarchyNotFoundException());
    }

    public async Task<PagedResult<ReportJobResource>> Handle(ListReportJobsQuery query, CancellationToken ct)
    {
        await stores.RequireStore(query.Actor, query.StoreId, ct);
        var kind = query.Kind?.Trim().ToUpperInvariant();
        if (kind != null && kind is not (ReportJobKind.Energy or ReportJobKind.Ohs)) throw new ArgumentException("kind must be ENERGY or OHS.");
        var status = query.Status?.Trim().ToUpperInvariant();
        if (status != null && !ReportJobStatus.All.Contains(status))
            throw new ArgumentException("status must be one of " + string.Join(", ", ReportJobStatus.All) + ".");
        var (rows, total) = await repository.List(query.StoreId, kind, status, (query.Page - 1) * query.PageSize, query.PageSize, ct);
        return PagedResult<ReportJobResource>.Of(rows.Select(Resource).ToList(), query.Page, query.PageSize, total);
    }

    private async Task<(ReportJobResource, bool)> Queue(UserId actor, string storeId, string kind, string format, DateTime fromUtc, DateTime toUtc,
        CancellationToken ct)
    {
        await stores.RequireStore(actor, storeId, ct);
        // A repeated click returns the request already waiting instead of generating the same report twice.
        var existing = (await repository.Active(storeId, kind, ct)).FirstOrDefault(j => j.SameRequest(kind, format, fromUtc, toUtc));
        if (existing != null) return (Resource(existing), false);
        var job = ReportJob.Queue(kind, storeId, actor.Value, format, fromUtc, toUtc, DateTime.UtcNow);
        repository.Add(job);
        await repository.Save(ct);
        signal.Notify();
        return (Resource(job), true);
    }

    public static ReportJobResource Resource(ReportJob j)
    {
        var download = j.Status != ReportJobStatus.Completed || j.ReportId == null ? null
            : j.Kind == ReportJobKind.Energy ? $"/api/v1/stores/{j.StoreId}/analytics/reports/{j.ReportId}/download"
            : $"/api/v1/stores/{j.StoreId}/compliance/reports/{j.ReportId}/download";
        var message = j.Status switch
        {
            ReportJobStatus.Queued when j.Attempts > 0 =>
                "The report service did not respond. The request stays queued and will be retried automatically.",
            ReportJobStatus.Queued => "The request is queued. Poll statusUrl until the report is COMPLETED.",
            ReportJobStatus.Processing => "The report is being generated.",
            ReportJobStatus.Completed => "The report is ready to download.",
            _ => "The report could not be generated. Check the period and try again."
        };
        return new(j.Id, j.Kind, j.StoreId, j.Status, j.Format, j.FromUtc, j.ToUtc, j.Attempts, j.CreatedAtUtc, j.StartedAtUtc, j.CompletedAtUtc,
            j.Status == ReportJobStatus.Queued ? j.NextAttemptAtUtc : null, j.ReportId, download,
            $"/api/v1/stores/{j.StoreId}/report-jobs/{j.Id}", j.LastError, message);
    }
}

/// <summary>Runs one claimed job with the requester's permissions, so the requester's store access is checked again.</summary>
public sealed class ReportJobProcessor(IReportJobRepository repository, EnergyReportCommandService energy, ComplianceAssessmentService compliance,
    ILogger<ReportJobProcessor> logger, IAuditTrail? audit = null)
{
    public static readonly TimeSpan GenerationTimeout = TimeSpan.FromSeconds(60);

    public async Task Run(string jobId, CancellationToken ct)
    {
        var job = await repository.FindById(jobId, ct);
        if (job == null || job.Status != ReportJobStatus.Processing) return;
        var actor = UserId.From(job.RequestedByUserId);
        var label = job.Kind == ReportJobKind.Energy ? $"Energy report ({job.Format})" : "OHS safety report";
        var period = $"{job.FromUtc:yyyy-MM-dd} to {job.ToUtc:yyyy-MM-dd}";
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(GenerationTimeout);
            var reportId = job.Kind == ReportJobKind.Energy
                ? (await energy.Handle(new GenerateEnergyReportCommand(actor, job.StoreId, job.FromUtc, job.ToUtc, job.Format), timeout.Token)).ReportId
                : (await compliance.Handle(new GenerateOhsReportCommand(actor, job.StoreId, job.FromUtc, job.ToUtc), timeout.Token)).ReportId;
            job.Complete(reportId, DateTime.UtcNow);
            await repository.Save(ct);
            audit?.Record(new AuditEvent(AuditEventTypes.ReportGenerated, Category(job), $"{label} for {period} generated (queued request)",
                job.Kind == ReportJobKind.Energy ? "EnergyReport" : "OhsReport", reportId, label, null, job.StoreId));
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Bad input or lost access cannot succeed on retry; anything else (timeout, provider or database failure) is retried.
            var permanent = e is ArgumentException or HierarchyNotFoundException or StoreNotAccessibleException;
            logger.LogWarning(e, "[Reports] Job {JobId} attempt {Attempt} failed (permanent: {Permanent})", job.Id, job.Attempts, permanent);
            repository.DiscardChanges();
            job = await repository.FindById(jobId, ct);
            if (job == null) return;
            job.Fail(permanent ? e.Message : e is OperationCanceledException ? "The report service did not respond in time." : "The report service failed.",
                permanent, DateTime.UtcNow);
            await repository.Save(ct);
            if (job.Status == ReportJobStatus.Failed)
                audit?.Record(new AuditEvent(AuditEventTypes.ReportFailed, Category(job), $"{label} for {period} failed: {job.LastError}",
                    "ReportJob", job.Id, label, null, job.StoreId));
        }
    }

    private static string Category(ReportJob job) => job.Kind == ReportJobKind.Energy ? AuditCategories.Operations : AuditCategories.Compliance;
}
