using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.AlertManagement.Domain;

public sealed record AlertScope(UserId Actor, string StoreId, string AreaId, string EquipmentId);
public sealed record StoreAlertScope(UserId Actor, string StoreId, string? EquipmentId = null);
/// <summary>Alert plus the names people recognise, for messages sent outside the app.</summary>
public sealed record AlertDescription(Alert Alert, string StoreName, string AreaName, string EquipmentName);
/// <summary>Alert of a store with the equipment it concerns (unscoped history for trusted internal callers).</summary>
public sealed record StoreAlertRecord(Alert Alert, string AreaName, string EquipmentName);

/// <summary>
///     Position of an alert in the active-alerts order: critical first (<see cref="SeverityRank"/> 0, others 1), newest first,
///     then by id. Keyset pagination continues strictly after it.
/// </summary>
public sealed record ActiveAlertPosition(int SeverityRank, DateTime CreatedAtUtc, string AlertId)
{
    public static int RankOf(string severity) => severity == "CRITICAL" ? 0 : 1;
    public static ActiveAlertPosition Of(Alert alert) => new(RankOf(alert.Severity), alert.CreatedAtUtc, alert.Id);
}

public interface IAlertRepository
{
    Task<Alert?> BySource(string bindingId, string readingId, CancellationToken ct);
    void Add(Alert alert);
    Task<Alert?> Find(AlertScope scope, string id, CancellationToken ct);
    Task<(List<Alert> Rows, int Total)> List(AlertScope scope, string? status, string? severity, int skip, int take, CancellationToken ct, DateTime? fromUtc = null, DateTime? toUtc = null);
    Task<(List<Alert> Rows, int Total)> ListStore(StoreAlertScope scope, string? status, string? severity, int skip, int take, CancellationToken ct, DateTime? fromUtc = null, DateTime? toUtc = null,
        AlertArchiveView? archive = null);
    /// <summary>Stages the user's archive of the alert (no-op when already archived); the caller saves.</summary>
    Task Archive(string userId, string alertId, DateTime nowUtc, CancellationToken ct);
    /// <summary>Stages the removal of the user's archive of the alert (no-op when not archived); the caller saves.</summary>
    Task Unarchive(string userId, string alertId, CancellationToken ct);
    /// <summary>
    ///     Tracked active telemetry alert of the equipment for the same anomaly type and severity, last seen within
    ///     <paramref name="cooldown"/> of <paramref name="capturedAtUtc"/> (including alerts staged in this unit of work), or null.
    /// </summary>
    Task<Alert?> ActiveTelemetryDuplicate(string equipmentId, string anomalyType, string severity, DateTime capturedAtUtc,
        TimeSpan cooldown, CancellationToken ct);
    /// <summary>Active (OPEN, ACKNOWLEDGED or ASSIGNED) alerts per equipment of the store.</summary>
    Task<Dictionary<string, (int Critical, int NonCritical)>> OpenCountsByEquipment(UserId actor, string storeId, CancellationToken ct);
    /// <summary>Store that contains the equipment (alert routing key), or null.</summary>
    Task<string?> StoreIdOfEquipment(string equipmentId, CancellationToken ct);
    /// <param name="acknowledgedBy">Recorded acknowledger; defaults to the scope actor (a worker acknowledges in its owner's scope).</param>
    Task Acknowledge(AlertScope scope, string id, DateTime now, CancellationToken ct, string? acknowledgedBy = null);
    /// <summary>
    ///     Active alerts of the store whose latest change is at or before <paramref name="upToSequence"/> (the snapshot), critical
    ///     first, newest first, then by id, starting strictly after <paramref name="after"/> when given.
    /// </summary>
    Task<List<Alert>> ListActivePage(StoreAlertScope scope, long upToSequence, ActiveAlertPosition? after, int take, CancellationToken ct);
    /// <summary>Whether the scope currently has an active critical earth-leakage alert (live, not limited to a page).</summary>
    Task<bool> HasActiveCriticalLeakage(StoreAlertScope scope, CancellationToken ct);
    /// <summary>Unscoped lookup for trusted internal callers (machine dispatch).</summary>
    Task<Alert?> FindById(string id, CancellationToken ct);
    Task<AlertDescription?> Describe(string id, CancellationToken ct);
    /// <summary>Tracked alert of a store the actor owns, for state transitions; null when missing or not owned.</summary>
    Task<(Alert Alert, string StoreId)?> FindForUpdate(UserId actor, string id, CancellationToken ct);
    /// <summary>Alerts of the store created in [fromUtc, toUtc), oldest first (no ownership check: internal callers authorize first).</summary>
    Task<List<StoreAlertRecord>> History(string storeId, DateTime fromUtc, DateTime toUtc, CancellationToken ct, string? severity = null);
    /// <summary>Last change sequence handed out for the store (0 when none).</summary>
    Task<long> LatestSequence(string storeId, CancellationToken ct);
    /// <summary>Alerts of the store whose latest change is in (afterSequence, upToSequence], oldest change first.</summary>
    Task<List<Alert>> ChangesSince(StoreAlertScope scope, long afterSequence, long upToSequence, int take, CancellationToken ct);
    /// <summary>Tracked open (not resolved) manual report of the equipment, newest first, or null.</summary>
    Task<Alert?> OpenManualReport(string equipmentId, CancellationToken ct);
    /// <summary>Tracked active telemetry alert of the equipment with this anomaly type (any severity), newest first, or null.</summary>
    Task<Alert?> ActiveOfType(string equipmentId, string anomalyType, CancellationToken ct);
    /// <summary>Alert of a store the actor owns (no tracking), or null.</summary>
    Task<Alert?> FindInStore(UserId actor, string storeId, string alertId, CancellationToken ct);
    /// <summary>Stages the record of a manual report submission (saved with the alert).</summary>
    void AddReport(ManualReportRecord report);
    /// <summary>Report the user already submitted in the store under this Idempotency-Key, or null.</summary>
    Task<ManualReportRecord?> ReportByClientKey(string storeId, string submittedByUserId, string clientRequestKey, CancellationToken ct);
    /// <summary>Forgets every staged change (after a failed save, before retrying in the same request).</summary>
    void DiscardPendingChanges();
    Task Save(CancellationToken ct);
}

public interface IReportPhotoRepository
{
    /// <summary>Report of the store, or null.</summary>
    Task<ManualReportRecord?> Report(string storeId, string reportId, CancellationToken ct);
    Task<int> PhotoCount(string reportId, CancellationToken ct);
    Task<ReportPhoto?> PhotoByProviderId(string reportId, string providerId, CancellationToken ct);
    /// <summary>Tracked upload signature issued under this provider id, or null.</summary>
    Task<ReportPhotoUpload?> Upload(string providerId, CancellationToken ct);
    Task<int> SignaturesIssuedSince(string reportId, DateTime sinceUtc, CancellationToken ct);
    void Add(ReportPhoto photo);
    void Add(ReportPhotoUpload upload);
    /// <summary>
    ///     Runs <paramref name="work"/> in a transaction that holds a row lock on the report, so concurrent registrations of the
    ///     same report are counted one after the other (the photo limit cannot be exceeded).
    /// </summary>
    Task<T> WithReportLock<T>(string reportId, Func<Task<T>> work, CancellationToken ct);
    /// <summary>Signatures issued before <paramref name="issuedBeforeUtc"/> that were never registered (tracked).</summary>
    Task<List<ReportPhotoUpload>> UnregisteredUploads(DateTime issuedBeforeUtc, int take, CancellationToken ct);
    /// <summary>Photos whose alert was resolved before <paramref name="resolvedBeforeUtc"/> (tracked).</summary>
    Task<List<ReportPhoto>> PhotosResolvedBefore(DateTime resolvedBeforeUtc, int take, CancellationToken ct);
    void Remove(ReportPhoto photo);
    void Remove(ReportPhotoUpload upload);
    Task Save(CancellationToken ct);
}
