namespace Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;

/// <summary>A notice for the store manager, sent by email (configured EMAIL routes) and to the in-app realtime feed.</summary>
public sealed record StoreManagerNotice(string Subject, string Body, string RealtimeEvent, object RealtimePayload);

/// <summary>Public ACL of Notifications: operational notices (shift handovers, compliance expirations...) for the store manager.</summary>
public interface IStoreManagerNotifier
{
    /// <returns>True when at least one channel accepted the notice. Never throws for delivery failures.</returns>
    Task<bool> Notify(string storeId, StoreManagerNotice notice, CancellationToken ct);
}
