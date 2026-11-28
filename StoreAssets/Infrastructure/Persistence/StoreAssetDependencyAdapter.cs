using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.StoreAssets.Application;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.StoreAssets.Infrastructure.Persistence;

/// <summary>Read-only dependency checks before a store asset is deleted, against the monolith's shared database.</summary>
public sealed class StoreAssetDependencyAdapter(ElectroLinkDbContext context) : IStoreAssetDependencyPort
{
    public Task<int> ActiveCriticalAlerts(IReadOnlyCollection<string> equipmentIds, CancellationToken ct)
    {
        var active = AlertStatus.Active.ToArray();
        return context.Alerts.AsNoTracking()
            .CountAsync(a => equipmentIds.Contains(a.EquipmentId) && a.Severity == "CRITICAL" && active.Contains(a.Status), ct);
    }

    public Task<bool> HasActiveSensorBinding(string equipmentId, CancellationToken ct) =>
        context.DeviceBindings.AsNoTracking().AnyAsync(b => b.EquipmentId == equipmentId && b.UnlinkedAtUtc == null, ct);

    public Task<int> ActiveDevices(string storeId, CancellationToken ct) =>
        context.Devices.AsNoTracking().CountAsync(d => d.StoreId == storeId && d.Status != DeviceStatus.Decommissioned, ct);

    public Task<int> Workers(string storeId, CancellationToken ct) =>
        context.Set<User>().AsNoTracking().CountAsync(u => u.Worker != null && u.Worker.StoreId == storeId, ct);
}
