using System.Globalization;

namespace Hampcoders.Electrolink.API.Shared.Application.Auditing;

/// <summary>Audit categories, used to filter a store's audit log.</summary>
public static class AuditCategories
{
    /// <summary>Sign-in, sign-out, credentials, worker accounts and denied access.</summary>
    public const string Security = "SECURITY";
    /// <summary>Acknowledging, assigning and resolving alerts; manual anomaly reports.</summary>
    public const string Alerts = "ALERTS";
    /// <summary>Thresholds, protocols, sensors, notification routes and the store hierarchy.</summary>
    public const string Configuration = "CONFIGURATION";
    /// <summary>Checklists, certificates, signatures and regulatory reports.</summary>
    public const string Compliance = "COMPLIANCE";
    /// <summary>Day-to-day kitchen operations: handovers, shifts, panel pauses, energy reports.</summary>
    public const string Operations = "OPERATIONS";
    /// <summary>Plain successful reads, recorded only when Audit:IncludeReads is enabled. Hidden from the log by default.</summary>
    public const string HttpRead = "HTTP_READ";

    public static readonly IReadOnlyList<string> All = [Security, Alerts, Configuration, Compliance, Operations, HttpRead];
}

/// <summary>Event types of the audit log. The list is open: generic CRUD calls are recorded as <c>{TARGET}_CREATED|UPDATED|DELETED</c>.</summary>
public static class AuditEventTypes
{
    public const string AlertAcknowledged = "ALERT_ACKNOWLEDGED";
    public const string AlertAssigned = "ALERT_ASSIGNED";
    public const string AlertResolved = "ALERT_RESOLVED";
    public const string AnomalyReported = "ANOMALY_REPORTED";
    public const string OnDutyWorkerChanged = "ON_DUTY_WORKER_CHANGED";
    public const string ThresholdUpdated = "THRESHOLD_UPDATED";
    public const string ShutdownProtocolUpdated = "SHUTDOWN_PROTOCOL_UPDATED";
    public const string PanelPaused = "PANEL_PAUSED";
    public const string PanelResumed = "PANEL_RESUMED";
    public const string SensorBound = "SENSOR_BOUND";
    public const string SensorUnbound = "SENSOR_UNBOUND";
    public const string WorkerCreated = "WORKER_CREATED";
    public const string WorkerUpdated = "WORKER_UPDATED";
    public const string WorkerDeactivated = "WORKER_DEACTIVATED";
    public const string WorkerReactivated = "WORKER_REACTIVATED";
    public const string WorkerPinReset = "WORKER_PIN_RESET";
    public const string WorkerJoinedViaQr = "WORKER_JOINED_VIA_QR";
    public const string WorkerInviteRotated = "WORKER_INVITE_ROTATED";
    public const string ComplianceSubmitted = "COMPLIANCE_SUBMITTED";
    public const string ChecklistDraftSaved = "CHECKLIST_DRAFT_SAVED";
    public const string CertificateRegistered = "CERTIFICATE_REGISTERED";
    public const string SignatureRegistered = "SIGNATURE_REGISTERED";
    public const string InspectorCreated = "INSPECTOR_CREATED";
    public const string InspectorUpdated = "INSPECTOR_UPDATED";
    public const string InspectorDeleted = "INSPECTOR_DELETED";
    public const string ReportRequested = "REPORT_REQUESTED";
    public const string ReportGenerated = "REPORT_GENERATED";
    public const string ReportFailed = "REPORT_FAILED";
    public const string ReportExported = "REPORT_EXPORTED";
    public const string ShiftHandoverRecorded = "SHIFT_HANDOVER_RECORDED";
    public const string SignIn = "SIGN_IN";
    public const string SignInFailed = "SIGN_IN_FAILED";
    public const string SignOut = "SIGN_OUT";
    public const string AccessDenied = "ACCESS_DENIED";
    public const string ResourceRead = "RESOURCE_READ";
}

/// <summary>One field change: <c>{ "old": ..., "new": ... }</c>.</summary>
public sealed record AuditChange(object? Old, object? New);

/// <summary>
///     What happened, in business terms, as recorded by the code that did it. The HTTP pipeline adds who (actor snapshot,
///     role, channel, IP), when and the outcome.
/// </summary>
/// <param name="StoreId">Store the event belongs to; required for events recorded outside an HTTP request.</param>
public sealed record AuditEvent(string EventType, string Category, string Summary, string? TargetType = null, string? TargetId = null,
    string? TargetName = null, IReadOnlyDictionary<string, AuditChange>? Changes = null, string? StoreId = null);

/// <summary>
///     Records the business meaning of the current action. Within a request the event enriches the request's audit entry
///     (written only once the response is known); outside a request (background jobs) it is written as a System entry.
/// </summary>
public interface IAuditTrail
{
    void Record(AuditEvent auditEvent);
}

/// <summary>Builds <c>{ field: { old, new } }</c> diffs, keeping only the fields that changed.</summary>
public sealed class AuditChangeSet
{
    private readonly Dictionary<string, AuditChange> _changes = new(StringComparer.Ordinal);

    public AuditChangeSet Add<T>(string field, T? oldValue, T? newValue)
    {
        if (!EqualityComparer<T>.Default.Equals(oldValue, newValue)) _changes[field] = new(oldValue, newValue);
        return this;
    }

    public int Count => _changes.Count;
    public IReadOnlyDictionary<string, AuditChange>? ToDictionaryOrNull() => _changes.Count == 0 ? null : _changes;

    /// <summary>"leakage max 0.50A -> 0.60A, ..." for the summary line, using the given labels and units.</summary>
    public string Describe(IReadOnlyDictionary<string, (string Label, string Unit)> labels) => string.Join(", ", _changes.Select(c =>
    {
        var (label, unit) = labels.TryGetValue(c.Key, out var l) ? l : (c.Key, "");
        return $"{label} {Format(c.Value.Old)}{unit} -> {Format(c.Value.New)}{unit}";
    }));

    private static string Format(object? value) => value switch
    {
        null => "none",
        float f => f.ToString("0.00", CultureInfo.InvariantCulture),
        double d => d.ToString("0.00", CultureInfo.InvariantCulture),
        IFormattable x => x.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };
}

/// <summary>Discards events (unit tests, tools).</summary>
public sealed class NullAuditTrail : IAuditTrail
{
    public static readonly NullAuditTrail Instance = new();
    public void Record(AuditEvent auditEvent) { }
}
