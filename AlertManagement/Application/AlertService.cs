using Hampcoders.Electrolink.API.Shared.Application.Auditing;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Application.Time;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.AlertManagement.Interfaces.Events;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.AlertManagement.Application;

/// <summary>
///     Stages alerts in the ingestion unit of work (the caller commits them with the measurement), together with
///     the external fallback dispatches the store's routes require. After the commit, <see cref="PublishCommitted"/>
///     raises <see cref="AlertRaisedEvent"/> so in-app clients are told.
/// </summary>
public sealed class AlertMaterializer(IAlertRepository repository, IAlertNotificationsFacade notifications, MediatR.IMediator mediator,
    IOnDutyWorkerPort roster, IWebhookEventPublisher webhooks, ILogger<AlertMaterializer> logger, IConfiguration configuration,
    IAlertNotificationPort realtime)
{
    /// <summary>Configuration key of the duplicate-alert cooldown in minutes (default 5; 0 disables de-duplication).</summary>
    public const string CooldownMinutesKey = "Alerts:DuplicateCooldownMinutes";
    public const int DefaultCooldownMinutes = 5;

    private readonly List<(string StoreId, Alert Alert)> _staged = [];
    /// <summary>Active alerts that absorbed a live repeat detection in this unit of work (pushed as updates after commit).</summary>
    private readonly Dictionary<string, (string StoreId, Alert Alert)> _updated = new(StringComparer.Ordinal);
    private readonly TimeSpan _cooldown = TimeSpan.FromMinutes(Math.Clamp(
        configuration.GetValue(CooldownMinutesKey, DefaultCooldownMinutes), 0, 24 * 60));

    /// <param name="live">
    ///     False for readings replayed after a connection loss: the alert is stored for the record, but nobody is
    ///     paged about a past event (that would sound alarms for conditions that may no longer exist).
    /// </param>
    /// <remarks>
    ///     While an active (unresolved) telemetry alert for the same equipment, anomaly type and severity was last seen
    ///     within the cooldown, a new detection is folded into it (repeatCount, lastDetectedAtUtc): no new alert, no external
    ///     dispatch, no n8n event and no realtime push. A higher severity is a different condition and still opens an alert.
    /// </remarks>
    public async Task Stage(DetectedMeasurement detection, CancellationToken ct, bool live = true)
    {
        if (await repository.BySource(detection.BindingId, detection.ReadingId, ct) != null) return;
        var alert = Alert.Open(detection);
        if (_cooldown > TimeSpan.Zero && await repository.ActiveTelemetryDuplicate(alert.EquipmentId, alert.AnomalyType,
                alert.Severity, alert.CapturedAtUtc, _cooldown, ct) is { } ongoing)
        {
            ongoing.RegisterRepeatDetection(alert.CapturedAtUtc);
            logger.LogDebug("[Alerts] Detection {ReadingId} folded into active alert {AlertId} ({RepeatCount} repeats)",
                detection.ReadingId, ongoing.Id, ongoing.RepeatCount);
            // Live repeats refresh the clients' copy (repeatCount, lastDetectedAtUtc); replays stay silent.
            if (live && !_staged.Any(s => s.Alert.Id == ongoing.Id)
                && await repository.StoreIdOfEquipment(ongoing.EquipmentId, ct) is { } ongoingStore)
                _updated[ongoing.Id] = (ongoingStore, ongoing);
            return;
        }
        var storeId = await repository.StoreIdOfEquipment(alert.EquipmentId, ct);
        if (storeId != null) alert.AttributeOnDutyWorker(await roster.OnDutyAt(storeId, alert.CapturedAtUtc, ct));
        repository.Add(alert);
        if (!live || storeId == null) return;
        await notifications.QueueExternal(AlertService.NotificationRequest(alert, storeId), ct);
        if (alert.IsCritical) webhooks.Enqueue(WebhookEvents.AlertCriticalCreated, storeId, AlertService.Raised(alert, storeId), alert.Id);
        _staged.Add((storeId, alert));
    }

    /// <summary>
    ///     Stages the alert of a scheduled-rule occurrence (connection lost, unusual consumption). An occurrence opens at most one
    ///     alert (deterministic id). While an active alert of the same type exists for the equipment, the occurrence is folded
    ///     into it as a repeat detection or ignored, depending on <see cref="RuleDetection.FoldIntoActive"/>.
    /// </summary>
    /// <returns>True when a new alert was staged.</returns>
    public async Task<bool> StageRule(RuleDetection detection, CancellationToken ct)
    {
        var id = Alert.RuleAlertId(detection.RuleKey);
        if (_staged.Any(s => s.Alert.Id == id) || await repository.FindById(id, ct) != null) return false;
        var anomalyType = AlertAnomalyType.FromDetection(detection.AnomalyType);
        if (await repository.ActiveOfType(detection.EquipmentId, anomalyType, ct) is { } ongoing)
        {
            if (!detection.FoldIntoActive) return false;
            ongoing.RegisterRepeatDetection(detection.DetectedAtUtc);
            if (await repository.StoreIdOfEquipment(ongoing.EquipmentId, ct) is { } ongoingStore) _updated[ongoing.Id] = (ongoingStore, ongoing);
            return false;
        }
        var storeId = await repository.StoreIdOfEquipment(detection.EquipmentId, ct);
        if (storeId == null) return false;
        var alert = Alert.OpenFromRule(detection);
        alert.AttributeOnDutyWorker(await roster.OnDutyAt(storeId, alert.CapturedAtUtc, ct));
        repository.Add(alert);
        await notifications.QueueExternal(AlertService.NotificationRequest(alert, storeId), ct);
        if (alert.IsCritical) webhooks.Enqueue(WebhookEvents.AlertCriticalCreated, storeId, AlertService.Raised(alert, storeId), alert.Id);
        _staged.Add((storeId, alert));
        return true;
    }

    /// <summary>Call after the unit of work committed. Never throws.</summary>
    public async Task PublishCommitted(CancellationToken ct)
    {
        var pending = _staged.ToArray();
        _staged.Clear();
        foreach (var (storeId, alert) in pending)
        {
            try
            {
                await mediator.Publish(new AlertRaisedEvent(storeId, AlertService.ToResource(alert, null)), ct);
                await mediator.Publish(AlertService.Raised(alert, storeId), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "[Alerts] Could not announce alert {AlertId}", alert.Id);
            }
        }
        var updated = _updated.Values.ToArray();
        _updated.Clear();
        foreach (var (storeId, alert) in updated)
            await AlertRealtime.PublishUpdated(realtime, logger, storeId, AlertService.ToResource(alert, null), ct);
    }
}

/// <summary>Outbound port: who was on shift in the store at a given time (shift roster of StoreManagement).</summary>
public interface IOnDutyWorkerPort
{
    Task<WorkerAttribution?> OnDutyAt(string storeId, DateTime atUtc, CancellationToken ct);
    /// <summary>Worker of one shift of the store's roster, or null when the shift does not exist in that store.</summary>
    Task<WorkerAttribution?> OfShift(string storeId, string shiftId, CancellationToken ct);
    /// <summary>Worker account (mobile) of the store, as code (DNI) and full name, or null.</summary>
    Task<WorkerAttribution?> OfWorkerAccount(string storeId, string workerId, CancellationToken ct);
}

public sealed record WorkerResource(string WorkerCode, string WorkerName);

/// <summary>Manager completes the on-duty attribution of an alert. Exactly one of WorkerId, ShiftId or WorkerCode (+ WorkerName).</summary>
public sealed record AssignOnDutyWorkerCommand(UserId Actor, string StoreId, string AlertId, string? WorkerId, string? ShiftId,
    string? WorkerCode, string? WorkerName);

/// <param name="NoExternalRoute">True when only the in-app feed (and n8n) carried the alert: no email, SMS or webhook route existed.</param>
/// <param name="Channels">One row per channel delivery, DASHBOARD_PUSH first, then external routes by tier, then n8n events.</param>
public sealed record AlertDeliveriesResource(string AlertId, string StoreId, string Severity, bool UsesDefaultThresholds,
    bool NoExternalRoute, IReadOnlyList<AlertChannelDelivery> Channels);

/// <param name="IsCriticalLeakage">True for a critical CURRENT_LEAKAGE alert: clients should sound the local alarm.</param>
/// <param name="Source">TELEMETRY (sensor reading) or MANUAL_REPORT (reported by staff).</param>
/// <param name="OnDutyWorker">Worker on shift when the incident happened, from the store's shift roster.</param>
/// <param name="RepeatCount">Later detections of the same condition folded into this alert during the cooldown.</param>
/// <param name="LastDetectedAtUtc">Capture time of the latest folded detection; null when there has been none.</param>
/// <param name="AttachedReports">Further staff reports attached to a manual incident, oldest first (empty otherwise).</param>
/// <param name="UsesDefaultThresholds">The equipment still used the system default thresholds when the alert was raised.</param>
/// <param name="OnDutyShiftId">Roster shift a manager took the on-duty worker from; null otherwise.</param>
/// <param name="OnDutyAssignedByUserId">Manager who completed the on-duty attribution; null when it was automatic.</param>
/// <param name="ReportId">Report that opened a manual incident; null for telemetry alerts.</param>
/// <param name="Photos">Photos of the opening report, oldest first (empty when there are none).</param>
public sealed record AlertResource(string Id, string? BindingId, string? ReadingId, string EquipmentId, string AnomalyType,
    string DetectionSeverity, string Severity, DateTime CapturedAtUtc, DateTime CreatedAtUtc, string Status,
    string? AcknowledgedByUserId, DateTime? AcknowledgedAtUtc, bool IsCriticalLeakage, string Source, string? ReportCategory,
    string? Description, WorkerResource? ReportedBy, WorkerResource? OnDutyWorker, string? AssignedTechnicianId,
    string? AssignedTechnicianName, string? AssignedByUserId, DateTime? AssignedAtUtc, string? ResolvedByUserId,
    DateTime? ResolvedAtUtc, string? ResolutionNotes, long Sequence, int RepeatCount = 0, DateTime? LastDetectedAtUtc = null,
    IReadOnlyList<AttachedReportResource>? AttachedReports = null, bool UsesDefaultThresholds = false, string? OnDutyShiftId = null,
    string? OnDutyAssignedByUserId = null, DateTime? OnDutyAssignedAtUtc = null, string? ReportId = null,
    IReadOnlyList<ReportPhotoResource>? Photos = null);

/// <summary>A further staff report attached to an open manual incident.</summary>
/// <param name="ReportId">Identifier of this report (photos are registered against it); null for reports attached before it existed.</param>
/// <param name="Photos">Photos of this report, oldest first.</param>
public sealed record AttachedReportResource(string Category, string Description, WorkerResource? ReportedBy, DateTime ReportedAtUtc,
    string? ReportId = null, IReadOnlyList<ReportPhotoResource>? Photos = null);

/// <summary>A photo of an anomaly report.</summary>
/// <param name="Url">Temporary link to the image; null when photo storage is not configured. Read the alert again for a fresh one.</param>
/// <param name="UrlExpiresAtUtc">When <paramref name="Url"/> stops working.</param>
/// <param name="ThumbnailUrl">Signed link to a 400x300 rendition.</param>
/// <param name="Format">jpg, png or webp, as stored by the provider.</param>
/// <param name="SizeBytes">Size of the stored file (after the metadata-stripping transformation).</param>
public sealed record ReportPhotoResource(string PhotoId, string? Url, DateTime? UrlExpiresAtUtc, string? ThumbnailUrl, string Format,
    long SizeBytes, int? Width, int? Height, DateTime UploadedAtUtc);

/// <param name="OpenCritical">Live count of active critical alerts in the scope (all of them, not only this page).</param>
/// <param name="OpenNonCritical">Live count of active non-critical alerts in the scope (all of them, not only this page).</param>
/// <param name="HasCriticalLeakage">Live: an active critical earth-leakage alert exists in the scope, on this page or not.</param>
/// <param name="Items">At most <c>limit</c> active alerts, critical first, newest first.</param>
/// <param name="LatestSequence">Snapshot the pages are cut at (the same on every page of one walk): pass it as afterSequence to
///     GET .../alerts/changes to receive what changed after the snapshot.</param>
/// <param name="HasMore">More active alerts of the snapshot follow: request the next page with <paramref name="NextCursor"/>.</param>
/// <param name="NextCursor">Cursor of the next page; null on the last one.</param>
public sealed record ActiveAlertsResource(string StoreId, DateTime GeneratedAtUtc, int OpenCritical, int OpenNonCritical,
    bool HasCriticalLeakage, IReadOnlyList<AlertResource> Items, long LatestSequence, bool HasMore = false, string? NextCursor = null);

/// <summary>Alerts created or changed after a sequence: the delta a reconnecting realtime client needs.</summary>
/// <param name="Items">Current state of every alert whose latest change is after the requested sequence, by sequence.</param>
/// <param name="LatestSequence">Cursor for the next call (afterSequence). Lower than the requested afterSequence when the
///     client's cursor is unknown to the server (e.g. after a data reset): reload the full lists then.</param>
/// <param name="HasMore">True when the page was cut at the limit: call again with LatestSequence right away.</param>
public sealed record AlertChangesResponse(IReadOnlyList<AlertResource> Items, long LatestSequence, bool HasMore);

/// <param name="ChannelConfigurationPending">The store has no external destination for this alert's severity.</param>
public sealed record AlertDispatchResultResource(string AlertId, string StoreId, string Severity, bool RealtimePublished,
    int ExternalDispatchesQueued, bool ChannelConfigurationPending = false);

/// <param name="AttachedToExistingIncident">An open report already existed for the equipment; this one was attached to it.</param>
/// <param name="ReportId">This submission, whether it opened the incident or was attached to an open one. Photos go to this id.</param>
/// <param name="Replayed">A retry with the same Idempotency-Key: nothing new was recorded.</param>
public sealed record ManualReportResult(AlertResource Alert, bool AttachedToExistingIncident, string Confirmation, string ReportId,
    [property: System.Text.Json.Serialization.JsonIgnore] bool Replayed = false);

/// <param name="SubmittedByUserId">User submitting the report (worker account or manager); defaults to <paramref name="Actor"/>.</param>
/// <param name="ClientRequestKey">Idempotency-Key: a retry with the same key returns the first report instead of a new one.</param>
public sealed record ReportEquipmentAnomalyCommand(UserId Actor, string StoreId, string AreaId, string EquipmentId, string Category,
    string Description, string? ReportedByWorkerCode, string? ReportedByWorkerName, string? SubmittedByUserId = null,
    string? ClientRequestKey = null);

/// <summary>The Idempotency-Key was already used by this user for a report with different content (422).</summary>
public sealed class AnomalyReportKeyReusedException()
    : Exception("This Idempotency-Key was already used for a different anomaly report."), ICodedError
{
    public string ErrorCode => ErrorCodes.IdempotencyKeyReused;
}
public sealed record AssignAlertCommand(UserId Actor, string AlertId, string TechnicianId, string? TechnicianName);
public sealed record ResolveAlertCommand(UserId Actor, string AlertId, string? Notes);

/// <summary>Alert and the store it belongs to, returned by the store-less alert commands (assign, resolve).</summary>
public sealed record AlertTransitionResult(string StoreId, AlertResource Alert);

public sealed class AlertService(IStoreAccessFacade stores, IAlertRepository repository, IAlertNotificationsFacade notifications,
    IAlertNotificationPort realtime, IOnDutyWorkerPort roster, MediatR.IMediator mediator, ILogger<AlertService> logger, IWebhookEventPublisher webhooks,
    EnergyMaintenance.Interfaces.ACL.ITechnicianDirectoryFacade technicians, IAuditTrail? audit = null,
    IReportPhotoStorage? photoStorage = null)
{
    public const int DefaultActivePageSize = 100;
    public const int MaxActivePageSize = 100;
    public const int MaxChangesPageSize = 200;
    private static readonly string[] Severities = ["CRITICAL", "NON_CRITICAL"];

    public async Task<PagedResult<AlertResource>> List(AlertScope scope, string? status, string? severity, int page, int pageSize, CancellationToken ct, string? from = null, string? to = null)
    {
        await Access(scope, ct);
        var interval = ValidateFilters(ref status, ref severity, page, pageSize, from, to);
        var (rows, total) = await repository.List(scope, status, severity, (page - 1) * pageSize, pageSize, ct, interval?.FromUtc, interval?.ToUtc);
        return PagedResult<AlertResource>.Of(rows.Select(Resource).ToList(), page, pageSize, total);
    }
    public async Task<PagedResult<AlertResource>> ListStore(StoreAlertScope scope, string? status, string? severity, int page, int pageSize, CancellationToken ct, string? from = null, string? to = null,
        AlertArchiveView? archive = null)
    {
        await StoreAccess(scope, ct);
        var interval = ValidateFilters(ref status, ref severity, page, pageSize, from, to);
        var (rows, total) = await repository.ListStore(scope, status, severity, (page - 1) * pageSize, pageSize, ct, interval?.FromUtc, interval?.ToUtc, archive);
        return PagedResult<AlertResource>.Of(rows.Select(Resource).ToList(), page, pageSize, total);
    }

    /// <summary>
    ///     One page of the active alerts (critical first, newest first, then by id), at most <paramref name="limit"/>. The first
    ///     page (no cursor) cuts a snapshot at the store's latest change sequence; later pages keep it, so a walk never repeats or
    ///     skips an alert. Anything that changes after the snapshot leaves it and arrives through
    ///     <see cref="Changes"/>(afterSequence = snapshot). Counters and the leakage flag are live and cover the whole scope.
    /// </summary>
    public async Task<ActiveAlertsResource> ListActive(StoreAlertScope scope, CancellationToken ct, int limit = DefaultActivePageSize,
        string? cursor = null)
    {
        if (limit is < 1 or > MaxActivePageSize) throw new ArgumentException($"limit must be between 1 and {MaxActivePageSize}.");
        var after = cursor == null ? null : AlertCursor.Decode(cursor, scope);
        await StoreAccess(scope, ct);
        // Read before the rows: every change up to it is committed, so a delta from this cursor misses nothing.
        var snapshot = after?.SnapshotSequence ?? await repository.LatestSequence(scope.StoreId, ct);
        var rows = await repository.ListActivePage(scope, snapshot, after?.After, limit + 1, ct);
        var hasMore = rows.Count > limit;
        if (hasMore) rows = rows.Take(limit).ToList();
        var counts = await repository.OpenCountsByEquipment(scope.Actor, scope.StoreId, ct);
        var relevant = scope.EquipmentId == null ? counts.Values : counts.Where(kv => kv.Key == scope.EquipmentId).Select(kv => kv.Value);
        var leakage = await repository.HasActiveCriticalLeakage(scope, ct);
        return new(scope.StoreId, DateTime.UtcNow, relevant.Sum(c => c.Critical), relevant.Sum(c => c.NonCritical), leakage,
            rows.Select(Resource).ToList(), snapshot, hasMore, hasMore ? AlertCursor.Continuing(snapshot, scope, rows[^1]).Encode() : null);
    }

    /// <summary>
    ///     Alerts of the store created or changed after <paramref name="afterSequence"/> (current state, one entry per alert),
    ///     so a client that reconnects to the hub fetches only what it missed.
    /// </summary>
    public async Task<AlertChangesResponse> Changes(StoreAlertScope scope, long afterSequence, int limit, CancellationToken ct)
    {
        if (afterSequence < 0 || limit is < 1 or > MaxChangesPageSize)
            throw new ArgumentException($"afterSequence must be 0 or greater and limit between 1 and {MaxChangesPageSize}.");
        await StoreAccess(scope, ct);
        var latest = await repository.LatestSequence(scope.StoreId, ct);
        var rows = afterSequence >= latest ? [] : await repository.ChangesSince(scope, afterSequence, latest, limit + 1, ct);
        var hasMore = rows.Count > limit;
        var items = rows.Take(limit).Select(Resource).ToList();
        return new(items, hasMore ? items[^1].Sequence : latest, hasMore);
    }

    /// <summary>
    ///     Trusted re-dispatch of a stored alert: pushes it to in-app clients again and queues any external route
    ///     the store requires that has not been queued yet. Idempotent for external routes.
    /// </summary>
    public async Task<AlertDispatchResultResource> Dispatch(string alertId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(alertId) || alertId.Length > 70) throw new ArgumentException("Invalid alertId.");
        var alert = await repository.FindById(alertId, ct) ?? throw new HierarchyNotFoundException();
        var storeId = await repository.StoreIdOfEquipment(alert.EquipmentId, ct) ?? throw new HierarchyNotFoundException();
        var queued = await notifications.QueueExternal(NotificationRequest(alert, storeId), ct);
        await repository.Save(ct);
        var published = await AlertRealtime.Publish(notifications, realtime, logger, storeId, Resource(alert), ct);
        var pending = queued == 0 && !await notifications.HasExternalRoute(storeId, alert.Severity, ct);
        if (pending) logger.LogWarning("[Alerts] Alert {AlertId}: store {StoreId} has no external destination for {Severity}; channel configuration pending",
            alert.Id, storeId, alert.Severity);
        return new(alert.Id, storeId, alert.Severity, published, queued, pending);
    }

    public async Task<AlertResource> Get(AlertScope scope, string id, CancellationToken ct)
    {
        await Access(scope, ct);
        return Resource(await repository.Find(scope, id, ct) ?? throw new HierarchyNotFoundException());
    }
    public async Task<AlertResource> Acknowledge(AlertScope scope, string id, CancellationToken ct, UserId? acknowledgedBy = null)
    {
        var before = await Get(scope, id, ct);
        await repository.Acknowledge(scope, id, DateTime.UtcNow, ct, acknowledgedBy?.Value);
        var after = await Get(scope, id, ct);
        if (after.Sequence != before.Sequence) await AlertRealtime.PublishUpdated(realtime, logger, scope.StoreId, after, ct);
        await AuditTransition(AuditEventTypes.AlertAcknowledged, scope.StoreId, id, before.Status, after.Status,
            after.Sequence != before.Sequence ? "acknowledged" : "acknowledged again (no change)", ct);
        return after;
    }

    /// <summary>
    ///     Mobile acknowledgement: a worker confirms having seen an active alert of their store. Same transition as the
    ///     manager's (OPEN → ACKNOWLEDGED, first wins; the alert stays active until resolved; ReceiveAlertUpdated is pushed), with the
    ///     worker recorded as acknowledger. Alerts of another store are indistinguishable from missing ones; resolved alerts
    ///     are refused.
    /// </summary>
    /// <param name="owner">Owner of the worker's store (authorizes the store).</param>
    public async Task<AlertResource> AcknowledgeForWorker(UserId owner, string storeId, UserId worker, string alertId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(alertId) || alertId.Length > 70) throw new HierarchyNotFoundException();
        var alert = await repository.FindById(alertId, ct) ?? throw new HierarchyNotFoundException();
        if (await repository.StoreIdOfEquipment(alert.EquipmentId, ct) != storeId) throw new HierarchyNotFoundException();
        if (alert.Status == AlertStatus.Resolved) throw new AlertAlreadyResolvedException(alert.Id, alert.ResolvedAtUtc);
        var equipment = await stores.RequireEquipmentInStore(owner, storeId, alert.EquipmentId, ct);
        return await Acknowledge(new AlertScope(owner, storeId, equipment.AreaId, equipment.EquipmentId), alertId, ct, worker);
    }

    /// <summary>
    ///     Archives (or unarchives) a resolved alert of the worker's store in the worker's own history. Idempotent. Only resolved alerts
    ///     can be archived (<see cref="AlertNotResolvedException"/>); unarchiving always works.
    /// </summary>
    public async Task<AlertResource> SetArchivedForWorker(UserId worker, string storeId, string alertId, bool archive, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(alertId) || alertId.Length > 70) throw new HierarchyNotFoundException();
        var alert = await repository.FindById(alertId, ct) ?? throw new HierarchyNotFoundException();
        if (await repository.StoreIdOfEquipment(alert.EquipmentId, ct) != storeId) throw new HierarchyNotFoundException();
        if (archive)
        {
            if (alert.Status != AlertStatus.Resolved) throw new AlertNotResolvedException(alert.Id, alert.Status);
            await repository.Archive(worker.Value, alert.Id, DateTime.UtcNow, ct);
        }
        else await repository.Unarchive(worker.Value, alert.Id, ct);
        await repository.Save(ct);
        return Resource(alert);
    }

    /// <summary>
    ///     Staff report of a visual or audible anomaly (noise, sparks, smell...), attributed to the reporting worker (or, when
    ///     none is given, the worker on shift) and routed like any other alert. Smoke, sparks and burning smell are CRITICAL.
    ///     A report about equipment that already has an open manual incident is attached to it: its category, description and
    ///     reporter are kept, and a high-hazard report escalates a non-critical incident to CRITICAL.
    /// </summary>
    public async Task<ManualReportResult> Handle(ReportEquipmentAnomalyCommand command, CancellationToken ct)
    {
        await stores.RequireEquipment(command.Actor, command.StoreId, command.AreaId, command.EquipmentId, ct);
        var submittedBy = string.IsNullOrWhiteSpace(command.SubmittedByUserId) ? command.Actor.Value : command.SubmittedByUserId.Trim();
        var clientKey = string.IsNullOrWhiteSpace(command.ClientRequestKey) ? null : command.ClientRequestKey.Trim();
        if (clientKey is { Length: > 128 }) throw new ArgumentException("Idempotency-Key must contain at most 128 characters.");
        var fingerprint = ManualReportRecord.Fingerprint(command.AreaId, command.EquipmentId, command.Category, command.Description);
        if (clientKey != null && await repository.ReportByClientKey(command.StoreId, submittedBy, clientKey, ct) is { } previous)
            return await Replay(previous, fingerprint, ct);
        var now = DateTime.UtcNow;
        var onDuty = await roster.OnDutyAt(command.StoreId, now, ct);
        WorkerAttribution? reporter = null;
        if (!string.IsNullOrWhiteSpace(command.ReportedByWorkerCode))
        {
            var code = command.ReportedByWorkerCode.Trim();
            var name = command.ReportedByWorkerName?.Trim();
            if (code.Length > 60 || (name != null && (name.Length == 0 || name.Length > 120)))
                throw new ArgumentException("reportedByWorkerCode must contain at most 60 characters and reportedByWorkerName at most 120.");
            reporter = new WorkerAttribution(code, name ?? (onDuty?.WorkerCode == code ? onDuty.WorkerName : code));
        }
        var reportId = ManualReportRecord.NewId();
        if (await repository.OpenManualReport(command.EquipmentId, ct) is { } existing)
        {
            var escalated = existing.AttachReport(now, command.Category, command.Description, reporter ?? onDuty, reportId);
            var record = ManualReportRecord.Record(reportId, existing.Id, command.StoreId, submittedBy, clientKey, fingerprint, now);
            repository.AddReport(record);
            return await Attach(existing, command, record, escalated, ct);
        }

        var alert = Alert.ReportManually(command.EquipmentId, command.Actor, command.Category, command.Description, reporter ?? onDuty, now, reportId);
        alert.AttributeOnDutyWorker(onDuty);
        repository.Add(alert);
        var opening = ManualReportRecord.Record(reportId, alert.Id, command.StoreId, submittedBy, clientKey, fingerprint, now);
        repository.AddReport(opening);
        await notifications.QueueExternal(NotificationRequest(alert, command.StoreId), ct);
        EnqueueManualReported(alert, command.StoreId, reportId, alert.ReportCategory!, alert.Description!, alert.ReportedByWorkerCode,
            alert.ReportedByWorkerName);
        if (alert.IsCritical) webhooks.Enqueue(WebhookEvents.AlertCriticalCreated, command.StoreId, Raised(alert, command.StoreId), alert.Id);
        if (await SaveOrReplay(opening, ct) is { } replayed) return replayed;
        var resource = Resource(alert);
        try
        {
            await mediator.Publish(new AlertRaisedEvent(command.StoreId, resource), ct);
            await mediator.Publish(Raised(alert, command.StoreId), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[Alerts] Could not announce alert {AlertId}", alert.Id);
        }
        return new(resource, false, alert.IsCritical
            ? "Report received as CRITICAL. The store manager has been alerted; keep away from the equipment."
            : "Report received. The store manager has been alerted.", reportId);
    }

    /// <summary>A retry of a report already recorded under the same Idempotency-Key: the first report, current incident state.</summary>
    private async Task<ManualReportResult> Replay(ManualReportRecord previous, string fingerprint, CancellationToken ct)
    {
        if (!string.Equals(previous.ContentFingerprint, fingerprint, StringComparison.Ordinal)) throw new AnomalyReportKeyReusedException();
        var alert = await repository.FindById(previous.AlertId, ct) ?? throw new HierarchyNotFoundException();
        var attached = alert.ReportId != previous.Id;
        return new(Resource(alert), attached, attached
            ? $"This report was already received and attached to incident {alert.Id}."
            : "This report was already received. The store manager has been alerted.", previous.Id, true);
    }

    /// <summary>
    ///     Saves a new report. When a parallel retry with the same Idempotency-Key was saved first (unique key index), nothing of
    ///     this attempt is kept and the winner's report is returned instead.
    /// </summary>
    private async Task<ManualReportResult?> SaveOrReplay(ManualReportRecord report, CancellationToken ct)
    {
        try
        {
            await repository.Save(ct);
            return null;
        }
        catch (Exception) when (report.ClientRequestKey != null)
        {
            repository.DiscardPendingChanges();
            if (await repository.ReportByClientKey(report.StoreId, report.SubmittedByUserId, report.ClientRequestKey, ct) is not { } winner) throw;
            return await Replay(winner, report.ContentFingerprint, ct);
        }
    }

    private async Task<ManualReportResult> Attach(Alert existing, ReportEquipmentAnomalyCommand command, ManualReportRecord report, bool escalated,
        CancellationToken ct)
    {
        var reportId = report.Id;
        var attached = existing.AttachedReports[^1];
        EnqueueManualReported(existing, command.StoreId, reportId, attached.Category, attached.Description, attached.ReportedByWorkerCode,
            attached.ReportedByWorkerName);
        if (escalated)
        {
            // Now critical: page the critical routes and tell n8n, as for a new critical alert.
            await notifications.QueueExternal(NotificationRequest(existing, command.StoreId), ct);
            webhooks.Enqueue(WebhookEvents.AlertCriticalCreated, command.StoreId, Raised(existing, command.StoreId), existing.Id);
        }
        if (await SaveOrReplay(report, ct) is { } replayed) return replayed;
        var resource = Resource(existing);
        await AlertRealtime.PublishUpdated(realtime, logger, command.StoreId, resource, ct);
        if (escalated)
        {
            try { await mediator.Publish(Raised(existing, command.StoreId), ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "[Alerts] Could not announce escalation of alert {AlertId}", existing.Id);
            }
        }
        return new(resource, true, escalated
            ? $"Your report was attached to open incident {existing.Id}, which is now CRITICAL. Keep away from the equipment."
            : $"An open report already exists for this equipment; your report was attached to incident {existing.Id}.", reportId);
    }

    private void EnqueueManualReported(Alert alert, string storeId, string reportId, string category, string description, string? workerCode,
        string? workerName) =>
        webhooks.Enqueue(WebhookEvents.AlertManualReported, storeId, new
        {
            alert = Raised(alert, storeId), reportId, category, description, reportedByWorkerCode = workerCode, reportedByWorkerName = workerName,
            attachedToExistingIncident = alert.AttachedReportCount > 0, attachedReportCount = alert.AttachedReportCount
        }, alert.Id);

    /// <summary>Assigns an unresolved alert of one of the actor's stores to a technician (status ASSIGNED).</summary>
    public async Task<AlertTransitionResult> Handle(AssignAlertCommand command, CancellationToken ct)
    {
        var (alert, storeId) = await RequireForUpdate(command.Actor, command.AlertId, ct);
        if (alert.Status == AlertStatus.Resolved) throw new AlertAlreadyResolvedException(alert.Id, alert.ResolvedAtUtc);
        var technician = await technicians.Find(storeId, (command.TechnicianId ?? "").Trim(), ct)
                         ?? throw new ArgumentException("technicianId does not match a technician of this store's directory.");
        if (!technician.IsAvailable)
        {
            var preferred = alert.IsCriticalLeakage || alert.Source == AlertSource.Telemetry ? "ELECTRICAL" : null;
            throw new TechnicianUnavailableException(technician.TechnicianId,
                await technicians.AvailableAlternatives(storeId, preferred ?? technician.Specialty, technician.TechnicianId, 5, ct));
        }
        var equipment = await stores.RequireEquipmentInStore(command.Actor, storeId, alert.EquipmentId, ct);
        var now = DateTime.UtcNow;
        var statusBefore = alert.Status;
        var technicianBefore = alert.AssignedTechnicianName;
        alert.Assign(command.Actor, technician.TechnicianId, technician.FullName, now);
        webhooks.Enqueue(WebhookEvents.MaintenanceRequested, storeId, new
        {
            alertId = alert.Id, storeId, storeName = await stores.StoreName(storeId, ct),
            equipment = new { equipment.EquipmentId, equipment.Name, equipment.AreaId, equipment.AreaName },
            anomalyType = alert.AnomalyType, severity = alert.Severity, urgency = alert.IsCritical ? "CRITICAL" : "NON_CRITICAL",
            isCriticalLeakage = alert.IsCriticalLeakage, description = alert.Description, detectedAtUtc = alert.CapturedAtUtc,
            targetResolutionByUtc = now + ResolutionWindow.For(alert.IsCritical),
            technician = new { technician.TechnicianId, technician.FullName, technician.Specialty, technician.Phone, technician.Email, technician.Company },
            requestedByUserId = command.Actor.Value, requestedAtUtc = now
        }, alert.Id);
        await repository.Save(ct);
        var resource = Resource(alert);
        await AlertRealtime.PublishUpdated(realtime, logger, storeId, resource, ct);
        await AuditTransition(AuditEventTypes.AlertAssigned, storeId, alert.Id, statusBefore, alert.Status,
            $"assigned to {technician.FullName}", ct, new AuditChangeSet().Add("technician", technicianBefore, technician.FullName));
        return new(storeId, resource);
    }

    /// <summary>Closes the incident (status RESOLVED) with optional resolution notes.</summary>
    public async Task<AlertTransitionResult> Handle(ResolveAlertCommand command, CancellationToken ct)
    {
        var (alert, storeId) = await RequireForUpdate(command.Actor, command.AlertId, ct);
        var now = DateTime.UtcNow;
        var statusBefore = alert.Status;
        alert.Resolve(command.Actor, command.Notes, now);
        webhooks.Enqueue(WebhookEvents.AlertResolved, storeId, new
        {
            alertId = alert.Id, storeId, equipmentId = alert.EquipmentId, severity = alert.Severity, notes = command.Notes,
            resolvedByUserId = command.Actor.Value, resolvedAtUtc = now
        }, alert.Id);
        await repository.Save(ct);
        var resource = Resource(alert);
        await AlertRealtime.PublishUpdated(realtime, logger, storeId, resource, ct);
        await AuditTransition(AuditEventTypes.AlertResolved, storeId, alert.Id, statusBefore, alert.Status, "resolved", ct);
        return new(storeId, resource);
    }

    /// <summary>
    ///     Completes or corrects who was on duty for an alert of the actor's store. Exactly one source: a worker account of the
    ///     store (<c>WorkerId</c>), a shift of the store's roster (<c>ShiftId</c>), or a free code and name (roster workers need
    ///     no account). The change is pushed as ReceiveAlertUpdated.
    /// </summary>
    public async Task<AlertTransitionResult> Handle(AssignOnDutyWorkerCommand command, CancellationToken ct)
    {
        var (alert, storeId) = await RequireForUpdate(command.Actor, command.AlertId, ct);
        if (storeId != command.StoreId) throw new HierarchyNotFoundException();
        var sources = new[] { command.WorkerId, command.ShiftId, command.WorkerCode }.Count(v => !string.IsNullOrWhiteSpace(v));
        if (sources != 1) throw new ArgumentException("Send exactly one of workerId, shiftId or workerCode (with workerName).");
        WorkerAttribution worker;
        string? shiftId = null;
        if (!string.IsNullOrWhiteSpace(command.WorkerId))
            worker = await roster.OfWorkerAccount(storeId, command.WorkerId.Trim(), ct)
                     ?? throw new ArgumentException("workerId does not match a worker account of this store.");
        else if (!string.IsNullOrWhiteSpace(command.ShiftId))
        {
            shiftId = command.ShiftId.Trim();
            worker = await roster.OfShift(storeId, shiftId, ct) ?? throw new ArgumentException("shiftId does not match a shift of this store.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(command.WorkerName)) throw new ArgumentException("workerName is required with workerCode.");
            worker = new WorkerAttribution(command.WorkerCode!.Trim(), command.WorkerName.Trim());
        }
        var onDutyBefore = alert.OnDutyWorkerName;
        alert.AssignOnDutyWorker(command.Actor, worker, shiftId, DateTime.UtcNow);
        await repository.Save(ct);
        var resource = Resource(alert);
        await AlertRealtime.PublishUpdated(realtime, logger, storeId, resource, ct);
        await AuditTransition(AuditEventTypes.OnDutyWorkerChanged, storeId, alert.Id, null, null, $"attributed to {worker.WorkerName}", ct,
            new AuditChangeSet().Add("onDutyWorker", onDutyBefore, worker.WorkerName));
        return new(storeId, resource);
    }

    /// <summary>Per-channel delivery status of an alert of the actor's store (in-app feed, external routes, n8n events).</summary>
    public async Task<AlertDeliveriesResource> Deliveries(UserId actor, string storeId, string alertId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(alertId) || alertId.Length > 70) throw new HierarchyNotFoundException();
        await stores.RequireStore(actor, storeId, ct);
        var alert = await repository.FindInStore(actor, storeId, alertId, ct) ?? throw new HierarchyNotFoundException();
        var channels = new List<AlertChannelDelivery>
        {
            // The in-app feed is published to the store's hub group when the alert is raised; there is no client receipt.
            new("DASHBOARD_PUSH", "SENT", null, null, 1, alert.CreatedAtUtc, alert.CreatedAtUtc, null, null, null)
        };
        channels.AddRange(await notifications.Deliveries(alert.Id, ct));
        return new(alert.Id, storeId, alert.Severity, alert.UsesDefaultThresholds,
            !channels.Any(c => c.Channel is not ("DASHBOARD_PUSH" or "N8N")), channels);
    }

    /// <summary>Audit line of an alert transition, e.g. "CURRENT_LEAKAGE alert on Horno 1 (Cocina) resolved".</summary>
    private async Task AuditTransition(string eventType, string storeId, string alertId, string? statusBefore, string? statusAfter, string verb,
        CancellationToken ct, AuditChangeSet? extra = null)
    {
        if (audit == null) return;
        var described = await repository.Describe(alertId, ct);
        var anomaly = described?.Alert.AnomalyType ?? "Alert";
        var where = described == null ? "" : $" on {described.EquipmentName} ({described.AreaName})";
        var changes = (extra ?? new AuditChangeSet()).Add("status", statusBefore, statusAfter);
        audit.Record(new AuditEvent(eventType, AuditCategories.Alerts, $"{anomaly} alert{where} {verb}", "Alert", alertId, anomaly,
            changes.ToDictionaryOrNull(), storeId));
    }

    private async Task<(Alert Alert, string StoreId)> RequireForUpdate(UserId actor, string alertId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(alertId) || alertId.Length > 70) throw new ArgumentException("Invalid alertId.");
        return await repository.FindForUpdate(actor, alertId, ct) ?? throw new HierarchyNotFoundException();
    }

    // Filters are case-insensitive for clients; stored values are upper case.
    private static ExplicitUtcInterval? ValidateFilters(ref string? status, ref string? severity, int page, int pageSize, string? from, string? to)
    {
        status = status?.Trim().ToUpperInvariant();
        severity = severity?.Trim().ToUpperInvariant();
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue
            || (status != null && !AlertStatus.All.Contains(status)) || (severity != null && !Severities.Contains(severity)))
            throw new ArgumentException("Invalid alert filter or pagination. status: OPEN|ACKNOWLEDGED|ASSIGNED|RESOLVED; severity: CRITICAL|NON_CRITICAL.");
        return from == null && to == null ? null : ExplicitUtcInterval.Parse(from, to);
    }
    private Task StoreAccess(StoreAlertScope scope, CancellationToken ct) => scope.EquipmentId == null
        ? stores.RequireStore(scope.Actor, scope.StoreId, ct)
        : stores.RequireEquipmentInStore(scope.Actor, scope.StoreId, scope.EquipmentId, ct);
    private Task<EquipmentSnapshot> Access(AlertScope s, CancellationToken ct) => stores.RequireEquipment(s.Actor, s.StoreId, s.AreaId, s.EquipmentId, ct);
    internal static AlertNotificationRequest NotificationRequest(Alert a, string storeId) => new(a.Id, storeId, a.Severity, a.IsCritical);
    internal static AlertRaised Raised(Alert a, string storeId) => new(a.Id, storeId, a.EquipmentId, a.AnomalyType, a.Severity, a.Source,
        a.IsCriticalLeakage, a.CreatedAtUtc);
    internal AlertResource ToResource(Alert a) => Resource(a);
    private AlertResource Resource(Alert a) => ToResource(a, photoStorage);

    /// <summary>API view of an alert. Photo links are signed for this read when <paramref name="storage"/> is given.</summary>
    internal static AlertResource ToResource(Alert a, IReportPhotoStorage? storage)
    {
        var now = DateTime.UtcNow;
        var photos = (a.Photos ?? []).OrderBy(p => p.UploadedAtUtc).ThenBy(p => p.Id, StringComparer.Ordinal)
            .Select(p => (p.ReportId, Resource: PhotoResource(p, storage, now))).ToList();
        IReadOnlyList<ReportPhotoResource> Of(string? reportId) =>
            reportId == null ? [] : photos.Where(p => p.ReportId == reportId).Select(p => p.Resource).ToList();
        return Assemble(a, Of);
    }

    internal static ReportPhotoResource PhotoResource(ReportPhoto p, IReportPhotoStorage? storage, DateTime nowUtc)
    {
        var links = storage?.Links(p.ProviderId, p.Format, nowUtc);
        return new(p.Id, links?.Url, links?.UrlExpiresAtUtc, links?.ThumbnailUrl, p.Format, p.SizeBytes, p.Width, p.Height, p.UploadedAtUtc);
    }

    private static AlertResource Assemble(Alert a, Func<string?, IReadOnlyList<ReportPhotoResource>> photosOf) => new(a.Id, a.BindingId, a.ReadingId, a.EquipmentId, a.AnomalyType,
        a.DetectionSeverity, a.Severity, a.CapturedAtUtc, a.CreatedAtUtc, a.Status, a.AcknowledgedByUserId, a.AcknowledgedAtUtc,
        a.IsCriticalLeakage, a.Source, a.ReportCategory, a.Description,
        a.ReportedByWorkerCode == null ? null : new WorkerResource(a.ReportedByWorkerCode, a.ReportedByWorkerName ?? a.ReportedByWorkerCode),
        a.OnDutyWorkerCode == null ? null : new WorkerResource(a.OnDutyWorkerCode, a.OnDutyWorkerName ?? a.OnDutyWorkerCode),
        a.AssignedTechnicianId, a.AssignedTechnicianName, a.AssignedByUserId, a.AssignedAtUtc, a.ResolvedByUserId, a.ResolvedAtUtc,
        a.ResolutionNotes, a.Sequence, a.RepeatCount, a.LastDetectedAtUtc,
        (a.AttachedReports ?? []).Select(r => new AttachedReportResource(r.Category, r.Description,
            r.ReportedByWorkerCode == null ? null : new WorkerResource(r.ReportedByWorkerCode, r.ReportedByWorkerName ?? r.ReportedByWorkerCode),
            r.ReportedAtUtc, r.ReportId, photosOf(r.ReportId))).ToList(), a.UsesDefaultThresholds, a.OnDutyShiftId, a.OnDutyAssignedByUserId,
        a.OnDutyAssignedAtUtc, a.ReportId, photosOf(a.ReportId));
}
