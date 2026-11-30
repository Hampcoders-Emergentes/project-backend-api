namespace Hampcoders.Electrolink.API.Analytics.Domain.Model.Aggregates;

public static class ReportJobKind
{
    /// <summary>Energy efficiency report (csv or pdf).</summary>
    public const string Energy = "ENERGY";
    /// <summary>Occupational health and safety dossier (pdf).</summary>
    public const string Ohs = "OHS";
}

public static class ReportJobStatus
{
    public const string Queued = "QUEUED";
    public const string Processing = "PROCESSING";
    public const string Completed = "COMPLETED";
    public const string Failed = "FAILED";
    public static readonly IReadOnlyList<string> All = [Queued, Processing, Completed, Failed];
    public static readonly IReadOnlyList<string> Active = [Queued, Processing];
}

/// <summary>
///     A report generation request processed in the background. QUEUED → PROCESSING → COMPLETED (with the generated report)
///     or, after <see cref="MaxAttempts"/> transient failures or one permanent failure, FAILED. A transient failure puts the
///     job back in the queue, so a report service that does not respond leaves the request queued instead of losing it.
/// </summary>
public sealed class ReportJob
{
    public const int MaxAttempts = 3;
    public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

    public string Id { get; private set; } = null!;
    public string Kind { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    public string RequestedByUserId { get; private set; } = null!;
    /// <summary>csv or pdf (energy reports); pdf for OHS dossiers.</summary>
    public string Format { get; private set; } = null!;
    public DateTime FromUtc { get; private set; }
    public DateTime ToUtc { get; private set; }
    public string Status { get; private set; } = null!;
    public int Attempts { get; private set; }
    public string? ReportId { get; private set; }
    public string? LastError { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? StartedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    /// <summary>Earliest time a queued job may be picked up (later than creation after a transient failure).</summary>
    public DateTime NextAttemptAtUtc { get; private set; }
    private ReportJob() { }

    public static ReportJob Queue(string kind, string storeId, string requestedBy, string format, DateTime fromUtc, DateTime toUtc, DateTime nowUtc)
    {
        if (kind is not (ReportJobKind.Energy or ReportJobKind.Ohs)) throw new ArgumentException("Unknown report kind.");
        if (toUtc <= fromUtc) throw new ArgumentException("from must precede to.");
        return new()
        {
            Id = "rjob-" + Guid.NewGuid().ToString("N"), Kind = kind, StoreId = storeId, RequestedByUserId = requestedBy, Format = format,
            FromUtc = fromUtc, ToUtc = toUtc, Status = ReportJobStatus.Queued, CreatedAtUtc = nowUtc, NextAttemptAtUtc = nowUtc
        };
    }

    public bool IsActive => ReportJobStatus.Active.Contains(Status);

    /// <summary>Same request as another one still waiting or running (used to answer a double click with the existing job).</summary>
    public bool SameRequest(string kind, string format, DateTime fromUtc, DateTime toUtc) =>
        Kind == kind && Format == format && FromUtc == fromUtc && ToUtc == toUtc;

    public void Complete(string reportId, DateTime nowUtc)
    {
        Status = ReportJobStatus.Completed;
        ReportId = reportId;
        LastError = null;
        CompletedAtUtc = nowUtc;
    }

    /// <summary>Transient failures are retried until <see cref="MaxAttempts"/>; permanent ones (bad input, lost access) are final.</summary>
    public void Fail(string error, bool permanent, DateTime nowUtc)
    {
        LastError = error.Length <= 500 ? error : error[..500];
        if (!permanent && Attempts < MaxAttempts)
        {
            Status = ReportJobStatus.Queued;
            NextAttemptAtUtc = nowUtc + RetryDelay;
            return;
        }
        Status = ReportJobStatus.Failed;
        CompletedAtUtc = nowUtc;
    }
}
