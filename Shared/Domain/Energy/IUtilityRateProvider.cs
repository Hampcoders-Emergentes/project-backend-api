namespace Hampcoders.Electrolink.API.Shared.Domain.Energy;

/// <summary>Outbound port: electricity tariff that applies to a store.</summary>
public interface IUtilityRateProvider
{
    Task<UtilityRateSchedule> ForStore(string storeId, CancellationToken ct);
}
