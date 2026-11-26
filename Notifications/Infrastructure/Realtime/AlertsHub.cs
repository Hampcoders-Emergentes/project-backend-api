using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Microsoft.AspNetCore.SignalR;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Realtime;

/// <summary>
///     Hub at /hubs/alerts. The IAM middleware authenticates the connection (Bearer header, or the
///     access_token query string for WebSockets). Clients call JoinStore(storeId); ownership is checked server-side.
///     Server → client events: "ReceiveAlert" and the store events of <see cref="Interfaces.ACL.IStoreRealtimeChannel"/>.
/// </summary>
public sealed class AlertsHub(IStoreAccessFacade stores) : Hub
{
    public static string Group(string storeId) => $"store:{storeId}";

    public async Task JoinStore(string storeId)
    {
        if (Context.GetHttpContext()?.Items["User"] is not User actor) throw new HubException("Unauthorized.");
        if (!await stores.CanManage(actor.Id, storeId, Context.ConnectionAborted)) throw new HubException("Store not found.");
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(storeId), Context.ConnectionAborted);
    }

    public Task LeaveStore(string storeId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(storeId), Context.ConnectionAborted);
}
