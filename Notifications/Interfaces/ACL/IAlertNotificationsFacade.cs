namespace Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;

/// <summary>An alert to route: identity, store and severity only (Notifications describes it through the AlertManagement ACL).</summary>
public sealed record AlertNotificationRequest(string AlertId, string StoreId, string Severity, bool IsCritical);

/// <summary>Delivery of one alert on one channel.</summary>
/// <param name="Channel">DASHBOARD_PUSH, EMAIL, SMS, WEBHOOK or N8N.</param>
/// <param name="Status">SENT, PENDING, STANDBY (fallback not activated), FAILED or SKIPPED_UNCONFIGURED.</param>
/// <param name="Destination">Masked destination (email, phone, URL host); null for the in-app feed and n8n.</param>
/// <param name="Tier">0 = primary; higher tiers are fallbacks activated in order. Null for DASHBOARD_PUSH and N8N.</param>
/// <param name="Event">n8n event name (N8N rows only).</param>
public sealed record AlertChannelDelivery(string Channel, string Status, string? Destination, int? Tier, int Attempts,
    DateTime? CreatedAtUtc, DateTime? SentAtUtc, string? LastError, string? RerouteReason, string? Event);

/// <summary>Public ACL of Notifications for Alert Management: external routing of alerts according to the store's preferences.</summary>
public interface IAlertNotificationsFacade
{
    /// <summary>
    ///     Stages a dispatch for every external route of the store (plus critical escalation) not queued yet, in the caller's
    ///     unit of work (the caller commits). Returns how many were staged.
    /// </summary>
    Task<int> QueueExternal(AlertNotificationRequest alert, CancellationToken ct);

    /// <summary>Whether the store routes this severity to the in-app dashboard (realtime push).</summary>
    Task<bool> RoutesToDashboard(string storeId, string severity, CancellationToken ct);

    /// <summary>Whether the store has at least one external destination (email, SMS, webhook) for this severity.</summary>
    Task<bool> HasExternalRoute(string storeId, string severity, CancellationToken ct);

    /// <summary>Queued external dispatches and n8n events of an alert, oldest first (the caller authorized the alert).</summary>
    Task<IReadOnlyList<AlertChannelDelivery>> Deliveries(string alertId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AlertChannelDelivery>>([]);
}
