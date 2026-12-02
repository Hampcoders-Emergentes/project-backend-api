namespace Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;

/// <summary>Platform events published to the n8n automation workflows (the "event" field of each webhook).</summary>
public static class WebhookEvents
{
    public const string AlertCriticalCreated = "alert.critical.created";
    public const string AlertManualReported = "alert.manual.reported";
    public const string MaintenanceRequested = "maintenance.requested";
    public const string AlertResolved = "alert.resolved";
    public const string DeviceOffline = "device.offline";
    public const string DeviceOnline = "device.online";
    public const string CertificateExpiring = "maintenance.certificate.expiring";
    public const string MaintenanceRecommended = "maintenance.recommended";
    public const string BudgetThresholdReached = "energy.budget.threshold_reached";
    public const string OffHoursDetected = "energy.offhours.detected";
    public const string OhsReportGenerated = "report.ohs.generated";
    public const string ShiftHandoverLogged = "shift.handover.logged";
    public const string SalesDemoRequested = "sales.demo.requested";
    public const string SubscriptionSuspended = "subscription.suspended";
    /// <summary>A store EMAIL/SMS notification n8n must deliver (used when no direct SMTP / SMS gateway is configured).</summary>
    public const string NotificationDispatchRequested = "notification.dispatch.requested";

    public static readonly IReadOnlyList<string> All =
    [
        AlertCriticalCreated, AlertManualReported, MaintenanceRequested, AlertResolved, DeviceOffline, DeviceOnline,
        CertificateExpiring, MaintenanceRecommended, BudgetThresholdReached, OffHoursDetected, OhsReportGenerated,
        ShiftHandoverLogged, SalesDemoRequested, SubscriptionSuspended, NotificationDispatchRequested
    ];
}

/// <summary>
///     Public ACL of Notifications: hands a platform event to the n8n webhook outbox. The event joins the caller's unit of
///     work (transactional outbox) and is delivered only if the caller's save commits. A no-op when n8n is not configured.
/// </summary>
public interface IWebhookEventPublisher
{
    /// <param name="eventName">One of <see cref="WebhookEvents"/>.</param>
    /// <param name="data">Serialized as the "data" object of the webhook body (camelCase JSON).</param>
    /// <param name="subjectId">Optional id of the record the event is about (e.g. an alert id), to report its delivery status.</param>
    void Enqueue(string eventName, string? storeId, object data, string? subjectId = null);
}
