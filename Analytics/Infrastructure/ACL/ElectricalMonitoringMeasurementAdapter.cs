using Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Energy;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.Analytics.Infrastructure.ACL;

/// <summary>Anti-corruption adapter: reads samples through the Electrical Monitoring and StoreAssets ACL facades.</summary>
public sealed class ElectricalMonitoringMeasurementAdapter(IStoreMeasurementFacade facade, IStoreAccessFacade access) : IStoreMeasurementPort
{
    public Task<StoreMeasurementSet> Load(UserId actor, string storeId, DateTime fromUtc, DateTime toUtc, CancellationToken ct) =>
        Translate(() => facade.PowerSamples(actor, storeId, fromUtc, toUtc, ct));

    public Task<StoreMeasurementSet> LoadEquipment(UserId actor, string storeId, string areaId, string equipmentId,
        DateTime fromUtc, DateTime toUtc, CancellationToken ct) =>
        Translate(() => facade.EquipmentPowerSamples(actor, storeId, areaId, equipmentId, fromUtc, toUtc, ct));


    public Task<bool> CanAccess(UserId actor, string storeId, CancellationToken ct) => access.CanManage(actor, storeId, ct);

    private static async Task<StoreMeasurementSet> Translate(Func<Task<StorePowerData>> load)
    {
        try
        {
            var data = await load();
            return new(data.EquipmentNames, data.Samples.Select(s => new PowerSample(s.EquipmentId, s.CapturedAtUtc, s.ActivePowerKw)).ToList());
        }
        catch (HierarchyNotFoundException)
        {
            throw new StoreNotAccessibleException();
        }
    }
}
