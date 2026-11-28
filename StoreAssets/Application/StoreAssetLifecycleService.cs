using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Repositories;

namespace Hampcoders.Electrolink.API.StoreAssets.Application;

/// <summary>Outbound port: what still depends on a store asset before it may be deleted (read-only checks across contexts).</summary>
public interface IStoreAssetDependencyPort
{
    /// <summary>Active (not resolved) CRITICAL alerts of the given equipment.</summary>
    Task<int> ActiveCriticalAlerts(IReadOnlyCollection<string> equipmentIds, CancellationToken ct);
    Task<bool> HasActiveSensorBinding(string equipmentId, CancellationToken ct);
    /// <summary>Registered devices of the store that are not decommissioned.</summary>
    Task<int> ActiveDevices(string storeId, CancellationToken ct);
    /// <summary>Worker accounts of the store (active or deactivated).</summary>
    Task<int> Workers(string storeId, CancellationToken ct);
}

/// <summary>
///     Rename and delete stores, areas and equipment. Deletion is soft (the row is hidden, its alerts and readings stay for
///     compliance) and refused while something still depends on the asset: active critical alerts, a bound sensor, child
///     areas or equipment, devices or workers. Each refusal is a 409 with a code naming what to remove first.
/// </summary>
public sealed class StoreAssetLifecycleService(StoreHierarchyService hierarchy, IStoreHierarchyRepository repository,
    IStoreAssetDependencyPort dependencies)
{
    public async Task<StoreResource> UpdateStore(UserId actor, string storeId, string? name, string? address, CancellationToken ct)
    {
        await hierarchy.GetStore(actor, storeId, ct);
        if (name == null && address == null) throw new ArgumentException("Send name and/or address.");
        var store = await repository.FindStoreAsync(actor, storeId, ct) ?? throw HierarchyNotFoundException.Store();
        store.Update(name, address);
        repository.Update(store);
        await repository.SaveAsync(ct);
        return await hierarchy.GetStore(actor, storeId, ct);
    }

    public async Task DeleteStore(UserId actor, string storeId, CancellationToken ct)
    {
        await hierarchy.GetStore(actor, storeId, ct);
        if (await repository.CountAreasAsync(storeId, ct) > 0)
            throw new StateConflictException("Delete the store's areas first.", ErrorCodes.HasDependents);
        if (await dependencies.ActiveDevices(storeId, ct) > 0)
            throw new StateConflictException("Decommission the store's devices first.", ErrorCodes.HasDependents);
        if (await dependencies.Workers(storeId, ct) > 0)
            throw new StateConflictException("Delete the store's worker accounts first.", ErrorCodes.HasDependents);
        var store = await repository.FindStoreAsync(actor, storeId, ct) ?? throw HierarchyNotFoundException.Store();
        store.MarkDeleted(DateTime.UtcNow);
        repository.Update(store);
        await repository.SaveAsync(ct);
    }

    public async Task<AreaResource> RenameArea(UserId actor, string storeId, string areaId, string name, CancellationToken ct)
    {
        await hierarchy.GetArea(actor, storeId, areaId, ct);
        var area = await repository.FindAreaAsync(actor, storeId, areaId, ct) ?? throw new HierarchyNotFoundException();
        area.Rename(name);
        repository.Update(area);
        await repository.SaveAsync(ct);
        return await hierarchy.GetArea(actor, storeId, areaId, ct);
    }

    public async Task DeleteArea(UserId actor, string storeId, string areaId, CancellationToken ct)
    {
        await hierarchy.GetArea(actor, storeId, areaId, ct);
        if (await repository.CountEquipmentInAreaAsync(areaId, ct) > 0)
            throw new StateConflictException("Delete the area's equipment first.", ErrorCodes.HasDependents);
        var area = await repository.FindAreaAsync(actor, storeId, areaId, ct) ?? throw new HierarchyNotFoundException();
        area.MarkDeleted(DateTime.UtcNow);
        repository.Update(area);
        await repository.SaveAsync(ct);
    }

    public async Task<EquipmentResource> RenameEquipment(UserId actor, string storeId, string areaId, string equipmentId, string name, CancellationToken ct)
    {
        await hierarchy.GetEquipment(actor, storeId, areaId, equipmentId, ct);
        var equipment = await repository.FindEquipmentAsync(actor, storeId, areaId, equipmentId, ct) ?? throw new HierarchyNotFoundException();
        equipment.Rename(name);
        repository.Update(equipment);
        await repository.SaveAsync(ct);
        return await hierarchy.GetEquipment(actor, storeId, areaId, equipmentId, ct);
    }

    public async Task DeleteEquipment(UserId actor, string storeId, string areaId, string equipmentId, CancellationToken ct)
    {
        await hierarchy.GetEquipment(actor, storeId, areaId, equipmentId, ct);
        if (await dependencies.ActiveCriticalAlerts([equipmentId], ct) > 0)
            throw new StateConflictException("The equipment has active critical alerts; resolve them first.", ErrorCodes.ActiveCriticalAlerts);
        if (await dependencies.HasActiveSensorBinding(equipmentId, ct))
            throw new StateConflictException("A sensor is bound to the equipment; unbind it first.", ErrorCodes.SensorBound);
        var equipment = await repository.FindEquipmentAsync(actor, storeId, areaId, equipmentId, ct) ?? throw new HierarchyNotFoundException();
        equipment.MarkDeleted(DateTime.UtcNow);
        repository.Update(equipment);
        await repository.SaveAsync(ct);
    }
}
