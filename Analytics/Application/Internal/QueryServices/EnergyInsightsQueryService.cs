using Hampcoders.Electrolink.API.Analytics.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Shared.Domain.Energy;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Analytics.Application.Internal.QueryServices;

public sealed record CompareConsumptionPeriodsQuery(UserId Actor, string StoreId, DateTime Period1FromUtc, DateTime Period1ToUtc,
    DateTime Period2FromUtc, DateTime Period2ToUtc);
/// <param name="SampleCount">Power samples captured inside the period (all equipment).</param>
public sealed record PeriodConsumptionResource(DateTime FromUtc, DateTime ToUtc, double Days, double Kwh, decimal Cost, double AverageDailyKwh,
    int SampleCount);
/// <param name="DataQuality">INSUFFICIENT_DATA when this equipment has fewer than MinimumSamples samples in either period.</param>
/// <param name="SampleCount">Samples of this equipment in its less-observed period.</param>
public sealed record EquipmentComparisonResource(string EquipmentId, string EquipmentName, double Period1Kwh, double Period2Kwh,
    decimal Period1Cost, decimal Period2Cost, double? KwhChangePercent, double? CostChangePercent, string DataQuality, int SampleCount,
    int MinimumSamples);
/// <param name="KwhChangePercent">(period2 - period1) / period1; null when period 1 consumed nothing.</param>
/// <param name="AverageDailyKwhChangePercent">Same on the daily average, so periods of different length compare fairly.</param>
/// <param name="DataQuality">INSUFFICIENT_DATA when either period has fewer than <paramref name="MinimumSamples"/> samples: a zero
///     or a 100% change then reflects missing telemetry, not consumption.</param>
/// <param name="SampleCount">Samples of the period with fewer samples.</param>
/// <param name="MinimumSamples">Samples each period needs (energy is integrated between consecutive samples).</param>
public sealed record ConsumptionComparisonResource(string StoreId, string Currency, PeriodConsumptionResource Period1,
    PeriodConsumptionResource Period2, double KwhDifference, decimal CostDifference, double? KwhChangePercent, double? CostChangePercent,
    double? AverageDailyKwhChangePercent, IReadOnlyList<EquipmentComparisonResource> Equipment,
    string DataQuality, int SampleCount, int MinimumSamples);

/// <summary>Consumption and cost of two periods compared (US25).</summary>
public sealed class EnergyInsightsQueryService(IStoreMeasurementPort measurements, IUtilityRateProvider rates)
{
    public async Task<ConsumptionComparisonResource> Handle(CompareConsumptionPeriodsQuery query, CancellationToken ct)
    {
        var tariff = await rates.ForStore(query.StoreId, ct);
        var p1 = await Consumption(query.Actor, query.StoreId, query.Period1FromUtc, query.Period1ToUtc, tariff, ct);
        var p2 = await Consumption(query.Actor, query.StoreId, query.Period2FromUtc, query.Period2ToUtc, tariff, ct);
        var period1 = Period(query.Period1FromUtc, query.Period1ToUtc, p1.Values.Values, p1.SampleCount);
        var period2 = Period(query.Period2FromUtc, query.Period2ToUtc, p2.Values.Values, p2.SampleCount);
        var sampleCount = Math.Min(p1.SampleCount, p2.SampleCount);
        var names = p1.Names.Concat(p2.Names).GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.First().Value);
        var equipment = names.Select(kv =>
        {
            var a = p1.Values.GetValueOrDefault(kv.Key);
            var b = p2.Values.GetValueOrDefault(kv.Key);
            var samples = Math.Min(p1.Counts.GetValueOrDefault(kv.Key), p2.Counts.GetValueOrDefault(kv.Key));
            return new EquipmentComparisonResource(kv.Key, kv.Value, Math.Round(a.Kwh, 6), Math.Round(b.Kwh, 6), EnergyCostCalculator.Round(a.Cost),
                EnergyCostCalculator.Round(b.Cost), ChangeRate.Percent(a.Kwh, b.Kwh), ChangeRate.Percent((double)a.Cost, (double)b.Cost),
                DataQuality.Evaluate(samples, EnergyIntegrator.MinimumSamples), samples, EnergyIntegrator.MinimumSamples);
        }).OrderByDescending(e => Math.Abs(e.Period2Kwh - e.Period1Kwh)).ThenBy(e => e.EquipmentName, StringComparer.Ordinal).ToList();
        return new(query.StoreId, tariff.Currency, period1, period2, Math.Round(period2.Kwh - period1.Kwh, 6), period2.Cost - period1.Cost,
            ChangeRate.Percent(period1.Kwh, period2.Kwh), ChangeRate.Percent((double)period1.Cost, (double)period2.Cost),
            ChangeRate.Percent(period1.AverageDailyKwh, period2.AverageDailyKwh), equipment,
            DataQuality.Evaluate(sampleCount, EnergyIntegrator.MinimumSamples), sampleCount, EnergyIntegrator.MinimumSamples);
    }

    private async Task<(IReadOnlyDictionary<string, string> Names, Dictionary<string, (double Kwh, decimal Cost)> Values, int SampleCount,
        Dictionary<string, int> Counts)> Consumption(
        UserId actor, string storeId, DateTime fromUtc, DateTime toUtc, UtilityRateSchedule tariff, CancellationToken ct)
    {
        var data = await measurements.Load(actor, storeId, fromUtc - EnergyIntegrator.DefaultMaxGap, toUtc, ct);
        var inPeriod = data.Samples.Where(s => s.CapturedAtUtc >= fromUtc && s.CapturedAtUtc < toUtc).ToList();
        var sampleCount = inPeriod.Count;
        var counts = inPeriod.GroupBy(s => s.EquipmentId).ToDictionary(g => g.Key, g => g.Count());
        var values = data.Samples.GroupBy(s => s.EquipmentId).ToDictionary(g => g.Key, g =>
        {
            var priced = EnergyCostCalculator.Price(EnergyIntegrator.Integrate(g.OrderBy(s => s.CapturedAtUtc).ToList(), fromUtc, toUtc,
                Granularity.Hourly), tariff);
            return (priced.Sum(b => b.Kwh), priced.Sum(b => b.Cost));
        });
        return (data.EquipmentNames, values, sampleCount, counts);
    }

    private static PeriodConsumptionResource Period(DateTime from, DateTime to, IReadOnlyCollection<(double Kwh, decimal Cost)> values,
        int sampleCount)
    {
        var kwh = values.Sum(v => v.Kwh);
        var days = (to - from).TotalDays;
        return new(from, to, Math.Round(days, 4), Math.Round(kwh, 6), EnergyCostCalculator.Round(values.Sum(v => v.Cost)), Math.Round(kwh / days, 6),
            sampleCount);
    }
}
