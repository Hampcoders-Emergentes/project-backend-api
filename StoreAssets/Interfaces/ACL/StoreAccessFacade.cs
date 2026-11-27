using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Application;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Repositories;

namespace Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;

public sealed record StoreSnapshot(string StoreId, string Name, string Address, DateTime? LastSyncAtUtc);
public sealed record StoreOwnership(string StoreId, string Name, UserId OwnerUserId);
public sealed record EquipmentSnapshot(string EquipmentId, string Name, string AreaId, string AreaName);

/// <summary>
///     Public ACL of Store &amp; Electrical Asset Management: store ownership and the store/area/equipment hierarchy as seen
///     by other contexts. The Require* methods throw <see cref="HierarchyNotFoundException"/> for anything missing or not
///     owned by the actor (deliberately indistinguishable).
/// </summary>
public interface IStoreAccessFacade
{
    /// <summary>False when the store does not exist, is not owned by the actor, or the identifier is malformed.</summary>
    Task<bool> CanManage(UserId actor, string storeId, CancellationToken ct);
    Task<StoreSnapshot> RequireStore(UserId actor, string storeId, CancellationToken ct);
    Task<EquipmentSnapshot> RequireEquipment(UserId actor, string storeId, string areaId, string equipmentId, CancellationToken ct);
    Task<EquipmentSnapshot> RequireEquipmentInStore(UserId actor, string storeId, string equipmentId, CancellationToken ct);
    /// <summary>Every equipment of the actor's store with its area.</summary>
    Task<IReadOnlyList<EquipmentSnapshot>> ListEquipment(UserId actor, string storeId, CancellationToken ct);
    /// <summary>Store name for internal jobs (no authorization), or null.</summary>
    Task<string?> StoreName(string storeId, CancellationToken ct);
    /// <summary>Owner (manager) of a store for internal use (worker-scoped operations), or null.</summary>
    Task<UserId?> OwnerOf(string storeId, CancellationToken ct);
    /// <summary>Every store with its owner, for scheduled jobs (no authorization), ordered by id.</summary>
    Task<IReadOnlyList<StoreOwnership>> ListAllStores(int skip, int take, CancellationToken ct);
}

public sealed class StoreAccessFacade(StoreHierarchyService hierarchy, IStoreHierarchyRepository stores) : IStoreAccessFacade
{
    private const int MaxRows = 1000;

    public async Task<bool> CanManage(UserId actor, string storeId, CancellationToken ct)
    {
        try { await hierarchy.GetStore(actor, storeId, ct); return true; }
        catch (Exception e) when (e is HierarchyNotFoundException or ArgumentException) { return false; }
    }

    public async Task<StoreSnapshot> RequireStore(UserId actor, string storeId, CancellationToken ct)
    {
        var store = await Guard(() => hierarchy.GetStore(actor, storeId, ct));
        return new(store.Id, store.Name, store.Address, store.LastEdgeSyncAtUtc);
    }

    public async Task<EquipmentSnapshot> RequireEquipment(UserId actor, string storeId, string areaId, string equipmentId, CancellationToken ct)
    {
        var equipment = await Guard(() => hierarchy.GetEquipment(actor, storeId, areaId, equipmentId, ct));
        var area = await Guard(() => hierarchy.GetArea(actor, storeId, equipment.AreaId, ct));
        return new(equipment.Id, equipment.Name, area.Id, area.Name);
    }

    public async Task<EquipmentSnapshot> RequireEquipmentInStore(UserId actor, string storeId, string equipmentId, CancellationToken ct)
    {
        var equipment = await Guard(() => hierarchy.GetEquipmentInStore(actor, storeId, equipmentId, ct));
        var area = await Guard(() => hierarchy.GetArea(actor, storeId, equipment.AreaId, ct));
        return new(equipment.Id, equipment.Name, area.Id, area.Name);
    }

    public async Task<IReadOnlyList<EquipmentSnapshot>> ListEquipment(UserId actor, string storeId, CancellationToken ct)
    {
        await RequireStore(actor, storeId, ct);
        var result = new List<EquipmentSnapshot>();
        foreach (var area in await stores.ListAreasAsync(actor, storeId, 0, MaxRows, ct))
            result.AddRange((await stores.ListEquipmentAsync(actor, storeId, area.Id, 0, MaxRows, ct))
                .Select(e => new EquipmentSnapshot(e.Id, e.Name, area.Id, area.Name)));
        return result;
    }

    public Task<string?> StoreName(string storeId, CancellationToken ct) => stores.StoreNameAsync(storeId, ct);

    public Task<UserId?> OwnerOf(string storeId, CancellationToken ct) => stores.StoreOwnerAsync(storeId, ct);

    public async Task<IReadOnlyList<StoreOwnership>> ListAllStores(int skip, int take, CancellationToken ct) =>
        (await stores.ListAllStoresAsync(skip, Math.Clamp(take, 1, 1000), ct)).Select(s => new StoreOwnership(s.Id, s.Name, s.OwnerUserId)).ToList();

    // Malformed identifiers are reported as "not found", like missing or foreign resources.
    private static async Task<T> Guard<T>(Func<Task<T>> action)
    {
        try { return await action(); }
        catch (ArgumentException) { throw new HierarchyNotFoundException(); }
    }
}
