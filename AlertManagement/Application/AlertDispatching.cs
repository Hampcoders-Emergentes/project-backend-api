using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using MediatR;

namespace Hampcoders.Electrolink.API.AlertManagement.Application;

/// <summary>Raised after an alert (and its queued dispatches) has been durably committed.</summary>
public sealed record AlertRaisedEvent(string StoreId, AlertResource Alert) : INotification;

/// <summary>Outbound port: pushes an alert to whoever is watching the store in real time (SignalR).</summary>
public interface IAlertNotificationPort
{
    /// <summary>A new alert ("ReceiveAlert").</summary>
    Task PublishAsync(string storeId, AlertResource alert, CancellationToken ct);
    /// <summary>
    ///     An existing alert changed ("ReceiveAlertUpdated"): acknowledged, assigned, resolved, escalated, a report attached,
    ///     or a repeat detection folded in. The payload is the full alert in its new state.
    /// </summary>
    Task PublishUpdatedAsync(string storeId, AlertResource alert, CancellationToken ct);
}

/// <summary>Pushes a committed alert to in-app clients (always, whatever the store's external routes). Never throws.</summary>
public sealed class AlertRaisedEventHandler(IAlertNotificationsFacade notifications, IAlertNotificationPort realtime,
    ILogger<AlertRaisedEventHandler> logger) : INotificationHandler<AlertRaisedEvent>
{
    public Task Handle(AlertRaisedEvent notification, CancellationToken ct) =>
        AlertRealtime.Publish(notifications, realtime, logger, notification.StoreId, notification.Alert, ct);
}

/// <summary>Best-effort realtime push shared by the event handler and the trusted re-dispatch.</summary>
internal static class AlertRealtime
{
    public static async Task<bool> Publish(IAlertNotificationsFacade notifications, IAlertNotificationPort realtime, ILogger logger,
        string storeId, AlertResource alert, CancellationToken ct)
    {
        try
        {
            // The in-app feed is a safety signal: it is never suppressed by the store's external routing (DASHBOARD_PUSH).
            await realtime.PublishAsync(storeId, alert, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The alert is stored and available through the active-alerts query.
            logger.LogError(ex, "[Alerts] Realtime delivery failed for alert {AlertId}", alert.Id);
            return false;
        }
    }

    /// <summary>Best-effort push of a changed alert. Never throws: clients recover through the changes and active queries.</summary>
    public static async Task PublishUpdated(IAlertNotificationPort realtime, ILogger logger, string storeId, AlertResource alert, CancellationToken ct)
    {
        try { await realtime.PublishUpdatedAsync(storeId, alert, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[Alerts] Realtime update failed for alert {AlertId}", alert.Id);
        }
    }
}
