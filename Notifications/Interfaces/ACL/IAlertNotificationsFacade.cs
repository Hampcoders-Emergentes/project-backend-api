namespace Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;

/// <summary>An alert to route: identity, store and severity only (Notifications describes it through the AlertManagement ACL).</summary>
public sealed record AlertNotificationRequest(string AlertId, string StoreId, string Severity, bool IsCritical);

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
}
