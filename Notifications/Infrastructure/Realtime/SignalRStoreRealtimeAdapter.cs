using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using Microsoft.AspNetCore.SignalR;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Realtime;

/// <summary>
///     Store events travel on the same hub and store group as alerts (/hubs/alerts, JoinStore), so a kitchen panel needs
///     a single connection. Events: "PanelPauseChanged", "ShiftHandover", "ComplianceNotice".
/// </summary>
public sealed class SignalRStoreRealtimeAdapter(IHubContext<AlertsHub> hub) : IStoreRealtimeChannel
{
    public Task PublishAsync(string storeId, string eventName, object payload, CancellationToken ct) =>
        hub.Clients.Group(AlertsHub.Group(storeId)).SendAsync(eventName, payload, ct);
}
