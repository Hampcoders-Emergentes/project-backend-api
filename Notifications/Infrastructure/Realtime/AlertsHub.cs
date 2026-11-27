using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Microsoft.AspNetCore.SignalR;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Realtime;

/// <summary>
///     Hub at /hubs/alerts. The IAM middleware authenticates the connection (Bearer header, or the
///     access_token query string for WebSockets). Store managers and the store's workers may connect.
///     Server → client events: "ReceiveAlert" and the store events of <see cref="Interfaces.ACL.IStoreRealtimeChannel"/>.
/// </summary>
/// <remarks>
///     Managers call JoinStore(storeId) for each store they own; ownership is checked server-side.
///     A worker joins the group of the store in its account automatically on connect; JoinStore accepts only that same store,
///     so a worker can never listen to another store.
/// </remarks>
public sealed class AlertsHub(IStoreAccessFacade stores) : Hub
{
    public static string Group(string storeId) => $"store:{storeId}";

    public override async Task OnConnectedAsync()
    {
        if (Actor() is { Role: AccessRole.Worker, Worker: { } worker })
            await Groups.AddToGroupAsync(Context.ConnectionId, Group(worker.StoreId), Context.ConnectionAborted);
        await base.OnConnectedAsync();
    }

    public async Task JoinStore(string storeId)
    {
        if (Actor() is not { } actor) throw new HubException("Unauthorized.");
        var allowed = actor.Role == AccessRole.Worker
            ? actor.Worker != null && string.Equals(actor.Worker.StoreId, storeId, StringComparison.Ordinal)
            : await stores.CanManage(actor.Id, storeId, Context.ConnectionAborted);
        if (!allowed) throw new HubException("Store not found.");
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(storeId), Context.ConnectionAborted);
    }

    public Task LeaveStore(string storeId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(storeId), Context.ConnectionAborted);

    private User? Actor() => Context.GetHttpContext()?.Items["User"] as User;
}
