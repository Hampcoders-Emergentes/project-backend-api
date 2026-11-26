using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.AlertManagement.Infrastructure.Realtime;

/// <summary>Pushes alerts to the store's realtime clients ("ReceiveAlert") through the Notifications ACL.</summary>
public sealed class RealtimeAlertNotificationAdapter(IStoreRealtimeChannel realtime) : IAlertNotificationPort
{
    public const string EventName = "ReceiveAlert";

    public Task PublishAsync(string storeId, AlertResource alert, CancellationToken ct) => realtime.PublishAsync(storeId, EventName, alert, ct);
}
