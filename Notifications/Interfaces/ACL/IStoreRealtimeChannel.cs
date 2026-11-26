namespace Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;

/// <summary>
///     Public ACL of Notifications: pushes an event to the clients watching a store in real time (SignalR /hubs/alerts,
///     group of the store). Events: "ReceiveAlert", "PanelPauseChanged", "ShiftHandover", "ComplianceNotice".
/// </summary>
public interface IStoreRealtimeChannel
{
    Task PublishAsync(string storeId, string eventName, object payload, CancellationToken ct);
}
