using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Services;
using Hampcoders.Electrolink.API.Shared.Domain.Energy;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Application;

public sealed record EnergyMeasurementSet(IReadOnlyDictionary<string, string> EquipmentNames, IReadOnlyList<PowerSample> Samples);

public sealed record EnergyElectricalSet(IReadOnlyDictionary<string, string> EquipmentNames,
    IReadOnlyDictionary<string, EquipmentOperatingLimits> Limits, IReadOnlyList<ElectricalSample> Samples);

/// <summary>The store is unknown or not owned by the actor (indistinguishable on purpose).</summary>
public sealed class StoreNotAccessibleException() : Exception("Store not found.");

/// <summary>Outbound port to Electrical Monitoring: samples of the actor's own store, ordered by equipment then capture time.</summary>
public interface IEnergyMeasurementPort
{
    Task<EnergyMeasurementSet> Load(UserId actor, string storeId, DateTime fromUtc, DateTime toUtc, CancellationToken ct);
    Task<EnergyElectricalSet> LoadElectrical(UserId actor, string storeId, DateTime fromUtc, DateTime toUtc, CancellationToken ct);
    Task<bool> CanAccess(UserId actor, string storeId, CancellationToken ct);
}
