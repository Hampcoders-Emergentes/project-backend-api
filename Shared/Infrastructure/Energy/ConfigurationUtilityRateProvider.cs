using Hampcoders.Electrolink.API.Shared.Domain.Energy;
using System.Globalization;
namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Energy;

/// <summary>
///     Tariff from configuration: "Analytics:UtilityRate" holds the default, and "Analytics:UtilityRate:Stores:{storeId}"
///     may override any of its keys for one store. Keys: Currency, BaseRatePerKwh, TimeZone, PeakRateFactor,
///     OffPeakRateFactor, PeakStartHour, PeakEndHour, LastUpdatedUtc (ISO date of the last rate review) and StaleAfterDays.
/// </summary>
public sealed class ConfigurationUtilityRateProvider(IConfiguration configuration) : IUtilityRateProvider
{
    public Task<UtilityRateSchedule> ForStore(string storeId, CancellationToken ct)
    {
        var defaults = configuration.GetSection("Analytics:UtilityRate");
        var store = defaults.GetSection("Stores").GetSection(storeId ?? "");
        string? Value(string key) => store[key] ?? defaults[key];
        decimal Decimal(string key, decimal fallback) =>
            decimal.TryParse(Value(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : fallback;
        int? Hour(string key) => int.TryParse(Value(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

        DateTime? updated = DateTime.TryParse(Value("LastUpdatedUtc"), CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var u) ? DateTime.SpecifyKind(u, DateTimeKind.Utc) : null;
        var staleAfter = Hour("StaleAfterDays") is { } days and > 0 ? days : UtilityRateSchedule.DefaultStaleAfterDays;

        return Task.FromResult(UtilityRateSchedule.Create(
            Value("Currency") ?? "PEN",
            Decimal("BaseRatePerKwh", 0.80m),
            Value("TimeZone") ?? "America/Lima",
            Decimal("PeakRateFactor", 1m),
            Decimal("OffPeakRateFactor", 1m),
            Hour("PeakStartHour") ?? (Value("PeakStartHour") == null ? 18 : null),
            Hour("PeakEndHour") ?? (Value("PeakEndHour") == null ? 23 : null)) with { LastUpdatedUtc = updated, StaleAfterDays = staleAfter });
    }
}
