using Hampcoders.Electrolink.API.AlertManagement.Interfaces.ACL;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Services;

/// <summary>Anti-corruption adapter: open alert counts through the Alert Management ACL.</summary>
public sealed class StoreAlertSummaryAdapter(IStoreAlertSummaryFacade alerts) : IStoreAlertSummaryPort
{
    public async Task<IReadOnlyDictionary<string, EquipmentAlertCounts>> OpenAlertCountsByEquipment(UserId actor, string storeId, CancellationToken ct) =>
        (await alerts.OpenAlertsByEquipment(actor, storeId, ct)).ToDictionary(kv => kv.Key, kv => new EquipmentAlertCounts(kv.Value.Critical, kv.Value.NonCritical));
}
