using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using MediatR;

namespace Hampcoders.Electrolink.API.AlertManagement.Application;

/// <summary>Raised after an alert (and its queued dispatches) has been durably committed.</summary>
public sealed record AlertRaisedEvent(string StoreId, AlertResource Alert) : INotification;

/// <summary>Outbound port: pushes an alert to whoever is watching the store in real time (SignalR).</summary>
public interface IAlertNotificationPort
{
    Task PublishAsync(string storeId, AlertResource alert, CancellationToken ct);
}

/// <summary>Pushes a committed alert to in-app clients when the store routes its severity to the dashboard. Never throws.</summary>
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
            if (!await notifications.RoutesToDashboard(storeId, alert.Severity, ct)) return false;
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
}
