using Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.ACL;
using Hampcoders.Electrolink.API.EnergyMaintenance.Application;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Services;
using Hampcoders.Electrolink.API.Shared.Domain.Energy;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.ACL;

/// <summary>Anti-corruption adapter: reads samples through the Electrical Monitoring and StoreAssets ACL facades.</summary>
public sealed class ElectricalMonitoringMeasurementAdapter(IStoreMeasurementFacade facade, IStoreAccessFacade access) : IEnergyMeasurementPort
{
    public async Task<EnergyMeasurementSet> Load(UserId actor, string storeId, DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        try
        {
            var data = await facade.PowerSamples(actor, storeId, fromUtc, toUtc, ct);
            return new(data.EquipmentNames, data.Samples.Select(s => new PowerSample(s.EquipmentId, s.CapturedAtUtc, s.ActivePowerKw)).ToList());
        }
        catch (HierarchyNotFoundException) { throw new StoreNotAccessibleException(); }
    }

    public async Task<EnergyElectricalSet> LoadElectrical(UserId actor, string storeId, DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        try
        {
            var data = await facade.ElectricalSamples(actor, storeId, fromUtc, toUtc, ct);
            return new(data.Equipment.ToDictionary(e => e.EquipmentId, e => e.Name),
                data.Equipment.ToDictionary(e => e.EquipmentId, e => new EquipmentOperatingLimits(e.NominalVoltage, e.MaxCurrentAmps, e.MinPowerFactor)),
                data.Samples.Select(s => new ElectricalSample(s.EquipmentId, s.CapturedAtUtc, s.Voltage, s.Current, s.PowerFactor)).ToList());
        }
        catch (HierarchyNotFoundException) { throw new StoreNotAccessibleException(); }
    }

    public Task<bool> CanAccess(UserId actor, string storeId, CancellationToken ct) => access.CanManage(actor, storeId, ct);
}
