using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using System.Security.Cryptography;
using System.Text;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.AlertManagement.Domain;

/// <param name="UsesDefaultThresholds">The equipment was evaluated with the system default thresholds.</param>
public sealed record DetectedMeasurement(string BindingId, string ReadingId, string EquipmentId, UserId OwnerUserId,
    string AnomalyType, string DetectionSeverity, DateTime CapturedAtUtc, DateTime DetectedAtUtc, bool UsesDefaultThresholds = false);

/// <summary>
///     A condition found by a scheduled rule rather than by one reading (sensor silent too long, consumption outside opening
///     hours). <paramref name="RuleKey"/> identifies the occurrence: the same key never opens a second alert.
/// </summary>
/// <param name="FoldIntoActive">When an active alert of the same type already exists for the equipment, count the occurrence
/// as a repeat detection of it (true) or ignore it (false).</param>
public sealed record RuleDetection(string RuleKey, string EquipmentId, UserId OwnerUserId, string AnomalyType, string DetectionSeverity,
    DateTime DetectedAtUtc, bool UsesDefaultThresholds, bool FoldIntoActive);

/// <summary>
///     Lifecycle of an alert. Every status except RESOLVED is <see cref="Active"/>: acknowledging an alert only says that
///     someone has seen it, while the hazard is still there until somebody resolves the incident. Active alerts
///     count in the active lists, counters, risk and safety evaluation and the panel-pause guard.
/// </summary>
public static class AlertStatus
{
    public const string Open = "OPEN";
    public const string Acknowledged = "ACKNOWLEDGED";
    public const string Assigned = "ASSIGNED";
    public const string Resolved = "RESOLVED";
    public static readonly IReadOnlyList<string> All = [Open, Acknowledged, Assigned, Resolved];
    public static readonly IReadOnlyList<string> Active = [Open, Acknowledged, Assigned];
}

/// <summary>Where the alert came from.</summary>
public static class AlertSource
{
    public const string Telemetry = "TELEMETRY";
    public const string ManualReport = "MANUAL_REPORT";
}

/// <summary>What a person on the kitchen floor noticed when reporting an anomaly by hand.</summary>
public static class ManualAnomalyCategory
{
    public const string AbnormalNoise = "ABNORMAL_NOISE";
    public const string Sparks = "SPARKS";
    public const string BurningSmell = "BURNING_SMELL";
    public const string Overheating = "OVERHEATING";
    public const string FlickeringLights = "FLICKERING_LIGHTS";
    public const string Smoke = "SMOKE";
    public const string Other = "OTHER";
    public static readonly IReadOnlyList<string> All = [AbnormalNoise, Sparks, BurningSmell, Overheating, FlickeringLights, Smoke, Other];
    /// <summary>Signs of fire or arcing: a report in one of these categories is CRITICAL from the start.</summary>
    public static readonly IReadOnlyList<string> HighHazard = [Smoke, Sparks, BurningSmell];
}

/// <summary>A further staff report attached to an open manual incident; kept so no observation is lost.</summary>
public sealed class AttachedReport
{
    /// <summary>Identifier of this submission (photos are registered against it); null for reports attached before it existed.</summary>
    public string? ReportId { get; private set; }
    public string Category { get; private set; } = null!;
    public string Description { get; private set; } = null!;
    public string? ReportedByWorkerCode { get; private set; }
    public string? ReportedByWorkerName { get; private set; }
    public DateTime ReportedAtUtc { get; private set; }
    private AttachedReport() { }
    internal static AttachedReport Of(string reportId, string category, string description, WorkerAttribution? reportedBy, DateTime atUtc) => new()
    {
        ReportId = reportId, Category = category, Description = description, ReportedByWorkerCode = reportedBy?.WorkerCode,
        ReportedByWorkerName = reportedBy?.WorkerName, ReportedAtUtc = atUtc
    };
}

/// <summary>Person attributed to an alert (who was on duty, who reported it).</summary>
public sealed record WorkerAttribution(string WorkerCode, string WorkerName);

public sealed class Alert
{
    public string Id { get; private set; } = null!;
    /// <summary>Sensor binding and reading that triggered the alert; null for alerts reported by hand.</summary>
    public string? BindingId { get; private set; }
    public string? ReadingId { get; private set; }
    public string EquipmentId { get; private set; } = null!;
    public string OwnerUserId { get; private set; } = null!;
    public string Source { get; private set; } = AlertSource.Telemetry;
    public string AnomalyType { get; private set; } = null!;
    public string DetectionSeverity { get; private set; } = null!;
    public string Severity { get; private set; } = null!;
    public DateTime CapturedAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public string Status { get; private set; } = AlertStatus.Open;
    /// <summary>Identifier of the report that opened this manual incident; null for telemetry alerts.</summary>
    public string? ReportId { get; private set; }
    public string? ReportCategory { get; private set; }
    public string? Description { get; private set; }
    public string? ReportedByWorkerCode { get; private set; }
    public string? ReportedByWorkerName { get; private set; }
    /// <summary>Further staff reports attached to this open manual incident.</summary>
    public int AttachedReportCount { get; private set; }
    public DateTime? LastReportedAtUtc { get; private set; }
    /// <summary>Category, description and reporter of every attached report, oldest first.</summary>
    public List<AttachedReport> AttachedReports { get; private set; } = [];
    /// <summary>Photos registered against the reports of this manual incident (opening and attached ones), oldest first.</summary>
    public IReadOnlyCollection<ReportPhoto> Photos => _photos;
    private readonly List<ReportPhoto> _photos = [];
    /// <summary>When a photo was last registered; changing it stamps a new change sequence.</summary>
    public DateTime? PhotosChangedAtUtc { get; private set; }
    public string? OnDutyWorkerCode { get; private set; }
    public string? OnDutyWorkerName { get; private set; }
    /// <summary>Shift the on-duty worker was taken from, when a manager attributed it from the roster.</summary>
    public string? OnDutyShiftId { get; private set; }
    /// <summary>Manager who completed or corrected the on-duty attribution; null when it was automatic.</summary>
    public string? OnDutyAssignedByUserId { get; private set; }
    public DateTime? OnDutyAssignedAtUtc { get; private set; }
    /// <summary>The triggering equipment still used the system default thresholds when the alert was raised.</summary>
    public bool UsesDefaultThresholds { get; private set; }
    public string? AcknowledgedByUserId { get; private set; }
    public DateTime? AcknowledgedAtUtc { get; private set; }
    public string? AssignedTechnicianId { get; private set; }
    public string? AssignedTechnicianName { get; private set; }
    public string? AssignedByUserId { get; private set; }
    public DateTime? AssignedAtUtc { get; private set; }
    public string? ResolvedByUserId { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public string? ResolutionNotes { get; private set; }
    /// <summary>
    ///     Position of this alert's latest change in its store's change stream: strictly increasing per store and stamped
    ///     every time the alert is created or changes state, so clients can ask for what changed after a sequence.
    ///     0 for alerts last changed before sequencing existed.
    /// </summary>
    public long Sequence { get; private set; }
    /// <summary>
    ///     Later detections of the same condition (equipment, anomaly type and severity) that were folded into this
    ///     still-active telemetry alert during the cooldown instead of opening new alerts.
    /// </summary>
    public int RepeatCount { get; private set; }
    /// <summary>Capture time of the latest folded detection; null while there has been none.</summary>
    public DateTime? LastDetectedAtUtc { get; private set; }
    /// <summary>When the condition was last observed: the latest folded detection, or the original capture.</summary>
    public DateTime LastSeenAtUtc => LastDetectedAtUtc ?? CapturedAtUtc;
    private Alert() { }
    public bool IsCritical => Severity == "CRITICAL";
    public bool IsActive => AlertStatus.Active.Contains(Status);
    /// <summary>Critical earth leakage: clients must sound the local alarm immediately.</summary>
    public bool IsCriticalLeakage => IsCritical && AnomalyType == AlertAnomalyType.CurrentLeakage;

    public static Alert Open(DetectedMeasurement source)
    {
        var severity = source.DetectionSeverity switch { "Critical" => "CRITICAL", "Low" or "Medium" or "High" => "NON_CRITICAL",
            _ => throw new ArgumentException("Unknown detection severity.") };
        if (string.IsNullOrWhiteSpace(source.AnomalyType) || source.CapturedAtUtc.Kind != DateTimeKind.Utc || source.DetectedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("A valid UTC detection is required.");
        // Length prefix makes the source pair unambiguous; the database also enforces source uniqueness.
        var key = source.BindingId.Length + ":" + source.BindingId + source.ReadingId;
        return new() { Id = "alert-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant(),
            BindingId = source.BindingId, ReadingId = source.ReadingId, EquipmentId = source.EquipmentId,
            OwnerUserId = source.OwnerUserId.Value, Source = AlertSource.Telemetry,
            AnomalyType = AlertAnomalyType.FromDetection(source.AnomalyType), DetectionSeverity = source.DetectionSeverity,
            Severity = severity, CapturedAtUtc = source.CapturedAtUtc, CreatedAtUtc = source.DetectedAtUtc,
            UsesDefaultThresholds = source.UsesDefaultThresholds };
    }

    /// <summary>Deterministic id of the alert a rule occurrence opens (so the occurrence can only open one alert).</summary>
    public static string RuleAlertId(string ruleKey) =>
        "alert-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("rule:" + ruleKey))).ToLowerInvariant();

    /// <summary>Telemetry alert raised by a scheduled rule; it has no triggering reading.</summary>
    public static Alert OpenFromRule(RuleDetection source)
    {
        if (string.IsNullOrWhiteSpace(source.RuleKey) || string.IsNullOrWhiteSpace(source.EquipmentId))
            throw new ArgumentException("A rule key and an equipment are required.");
        var severity = source.DetectionSeverity switch { "Critical" => "CRITICAL", "Low" or "Medium" or "High" => "NON_CRITICAL",
            _ => throw new ArgumentException("Unknown detection severity.") };
        var at = Truncate(RequireUtc(source.DetectedAtUtc));
        return new() { Id = RuleAlertId(source.RuleKey), EquipmentId = source.EquipmentId, OwnerUserId = source.OwnerUserId.Value,
            Source = AlertSource.Telemetry, AnomalyType = AlertAnomalyType.FromDetection(source.AnomalyType),
            DetectionSeverity = source.DetectionSeverity, Severity = severity, CapturedAtUtc = at, CreatedAtUtc = at,
            UsesDefaultThresholds = source.UsesDefaultThresholds };
    }

    /// <summary>
    ///     Anomaly seen or heard by staff (noise, sparks, smell...). Smoke, sparks and burning smell are signs of fire or arcing
    ///     and are CRITICAL at once (they page and unlock panels like a critical sensor alert); other categories are NON_CRITICAL.
    /// </summary>
    public static Alert ReportManually(string equipmentId, UserId owner, string category, string description,
        WorkerAttribution? reportedBy, DateTime nowUtc, string? reportId = null)
    {
        category = ManualCategory(category);
        description = ManualDescription(description);
        if (string.IsNullOrWhiteSpace(equipmentId)) throw new ArgumentException("equipmentId is required.");
        var now = Truncate(RequireUtc(nowUtc));
        var critical = ManualAnomalyCategory.HighHazard.Contains(category);
        return new()
        {
            Id = "alert-" + Guid.NewGuid().ToString("N"), EquipmentId = equipmentId, OwnerUserId = owner.Value,
            ReportId = reportId ?? ManualReportRecord.NewId(),
            Source = AlertSource.ManualReport, AnomalyType = AlertAnomalyType.ManualReport, DetectionSeverity = critical ? "High" : "Medium",
            Severity = critical ? "CRITICAL" : "NON_CRITICAL", CapturedAtUtc = now, CreatedAtUtc = now, ReportCategory = category,
            Description = description, ReportedByWorkerCode = reportedBy?.WorkerCode, ReportedByWorkerName = reportedBy?.WorkerName
        };
    }

    /// <summary>
    ///     A new staff report about the same equipment joins this open manual incident instead of opening another. Its
    ///     category, description and reporter are kept in <see cref="AttachedReports"/>. A high-hazard report escalates a
    ///     non-critical incident to CRITICAL.
    /// </summary>
    /// <returns>True when the incident was escalated to CRITICAL by this report.</returns>
    public bool AttachReport(DateTime nowUtc, string category, string description, WorkerAttribution? reportedBy, string? reportId = null)
    {
        if (Source != AlertSource.ManualReport || Status == AlertStatus.Resolved)
            throw new AlertStateException("Only open manual reports accept attached reports.");
        category = ManualCategory(category);
        description = ManualDescription(description);
        var now = Truncate(RequireUtc(nowUtc));
        AttachedReports ??= [];
        AttachedReports.Add(AttachedReport.Of(reportId ?? ManualReportRecord.NewId(), category, description, reportedBy, now));
        AttachedReportCount++;
        LastReportedAtUtc = now;
        if (IsCritical || !ManualAnomalyCategory.HighHazard.Contains(category)) return false;
        Severity = "CRITICAL";
        DetectionSeverity = "High";
        return true;
    }

    private static string ManualCategory(string category)
    {
        category = (category ?? "").Trim().ToUpperInvariant();
        if (!ManualAnomalyCategory.All.Contains(category))
            throw new ArgumentException("category must be one of " + string.Join(", ", ManualAnomalyCategory.All) + ".");
        return category;
    }

    private static string ManualDescription(string description)
    {
        if (string.IsNullOrWhiteSpace(description) || description.Trim().Length > 1000)
            throw new ArgumentException("description is required and must contain at most 1000 characters.");
        return description.Trim();
    }

    /// <summary>
    ///     A new detection of the condition this active telemetry alert already reports. It is folded in (counted, last
    ///     seen time moved forward) instead of opening another alert, so a persistent fault pages people once.
    /// </summary>
    public void RegisterRepeatDetection(DateTime capturedAtUtc)
    {
        if (Source != AlertSource.Telemetry || !IsActive)
            throw new AlertStateException("Only active telemetry alerts absorb repeated detections.");
        var at = Truncate(RequireUtc(capturedAtUtc));
        RepeatCount++;
        // A replayed (older) detection is counted but never moves the last-seen time backwards.
        LastDetectedAtUtc = at > LastSeenAtUtc ? at : LastSeenAtUtc;
    }

    /// <summary>
    ///     Photos are accepted while the incident is active and, once resolved, for <paramref name="afterResolution"/> more, so
    ///     photos queued offline on the phone are not lost when the manager resolves quickly.
    /// </summary>
    public bool AcceptsPhotos(DateTime nowUtc, TimeSpan afterResolution) =>
        Source == AlertSource.ManualReport && (Status != AlertStatus.Resolved || ResolvedAtUtc + afterResolution >= nowUtc);

    /// <summary>A photo was registered against one of this incident's reports (the alert changes, so clients are told).</summary>
    public void RecordPhotoAdded(DateTime nowUtc)
    {
        if (Source != AlertSource.ManualReport) throw new AlertStateException("Only manual reports carry photos.");
        PhotosChangedAtUtc = Truncate(RequireUtc(nowUtc));
    }

    /// <summary>Stamps the store-wide change sequence allocated when this change is persisted.</summary>
    public void AssignSequence(long sequence)
    {
        if (sequence <= 0) throw new ArgumentOutOfRangeException(nameof(sequence), "Alert sequences start at 1.");
        Sequence = sequence;
    }

    /// <summary>Records who was working when the incident happened (shift roster), for accountability.</summary>
    public void AttributeOnDutyWorker(WorkerAttribution? worker)
    {
        OnDutyWorkerCode = worker?.WorkerCode;
        OnDutyWorkerName = worker?.WorkerName;
    }

    /// <summary>
    ///     A manager completes (or corrects) the on-duty attribution when the roster had nobody for the alert's time. Allowed
    ///     in any status, resolved included, because it serves accountability after the fact.
    /// </summary>
    public void AssignOnDutyWorker(UserId actor, WorkerAttribution worker, string? shiftId, DateTime nowUtc)
    {
        RequireOwner(actor);
        ArgumentNullException.ThrowIfNull(worker);
        if (string.IsNullOrWhiteSpace(worker.WorkerCode) || worker.WorkerCode.Trim().Length > 60)
            throw new ArgumentException("workerCode is required and must contain at most 60 characters.");
        if (string.IsNullOrWhiteSpace(worker.WorkerName) || worker.WorkerName.Trim().Length > 120)
            throw new ArgumentException("workerName is required and must contain at most 120 characters.");
        OnDutyWorkerCode = worker.WorkerCode.Trim();
        OnDutyWorkerName = worker.WorkerName.Trim();
        OnDutyShiftId = shiftId;
        OnDutyAssignedByUserId = actor.Value;
        OnDutyAssignedAtUtc = Truncate(RequireUtc(nowUtc));
    }

    public void Acknowledge(UserId actor, DateTime now)
    {
        RequireOwner(actor);
        if (Status != AlertStatus.Open) return;
        Status = AlertStatus.Acknowledged; AcknowledgedByUserId = actor.Value;
        AcknowledgedAtUtc = Truncate(RequireUtc(now));
    }

    /// <summary>Hands an unresolved alert to a technician; reassigning replaces the previous technician.</summary>
    public void Assign(UserId actor, string technicianId, string? technicianName, DateTime now)
    {
        RequireOwner(actor);
        if (Status == AlertStatus.Resolved) throw new AlertStateException("A resolved alert cannot be assigned.");
        if (string.IsNullOrWhiteSpace(technicianId) || technicianId.Trim().Length > 100)
            throw new ArgumentException("technicianId is required and must contain at most 100 characters.");
        if (technicianName != null && (technicianName.Trim().Length == 0 || technicianName.Trim().Length > 120))
            throw new ArgumentException("technicianName must contain between 1 and 120 characters.");
        Status = AlertStatus.Assigned;
        AssignedTechnicianId = technicianId.Trim();
        AssignedTechnicianName = technicianName?.Trim();
        AssignedByUserId = actor.Value;
        AssignedAtUtc = Truncate(RequireUtc(now));
    }

    public void Resolve(UserId actor, string? notes, DateTime now)
    {
        RequireOwner(actor);
        if (Status == AlertStatus.Resolved) throw new AlertStateException("The alert is already resolved.");
        if (notes != null && notes.Trim().Length > 1000) throw new ArgumentException("notes must contain at most 1000 characters.");
        Status = AlertStatus.Resolved;
        ResolvedByUserId = actor.Value;
        ResolvedAtUtc = Truncate(RequireUtc(now));
        ResolutionNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    private void RequireOwner(UserId actor)
    {
        if (actor.Value != OwnerUserId) throw new ArgumentException("Actor does not own the alert.");
    }

    private static DateTime RequireUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : throw new ArgumentException("UTC time required.");

    // PostgreSQL timestamps keep microseconds.
    private static DateTime Truncate(DateTime value) => new(value.Ticks - value.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);
}

/// <summary>The requested transition is not allowed in the alert's current status.</summary>
public sealed class AlertStateException(string message) : Exception(message);
