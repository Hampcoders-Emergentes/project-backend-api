using Hampcoders.Electrolink.API.IoTDevices.Interfaces.Events;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using MediatR;

namespace Hampcoders.Electrolink.API.Notifications.Application;

/// <summary>Forwards IoT Device Management connectivity changes to n8n (device.offline / device.online).</summary>
public sealed class DeviceConnectivityWebhooks(IWebhookEventPublisher webhooks, IWebhookDeliveryRepository deliveries)
    : INotificationHandler<DeviceWentOffline>, INotificationHandler<DeviceCameOnline>
{
    public async Task Handle(DeviceWentOffline e, CancellationToken ct)
    {
        webhooks.Enqueue(WebhookEvents.DeviceOffline, e.StoreId,
            new { deviceId = e.DeviceId, storeId = e.StoreId, lastSeenAtUtc = e.LastSeenAtUtc, detectedAtUtc = e.DetectedAtUtc });
        await deliveries.Save(ct);
    }

    public async Task Handle(DeviceCameOnline e, CancellationToken ct)
    {
        webhooks.Enqueue(WebhookEvents.DeviceOnline, e.StoreId, new { deviceId = e.DeviceId, storeId = e.StoreId, atUtc = e.AtUtc });
        await deliveries.Save(ct);
    }
}
