using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using System.Globalization;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Application;

/// <summary>Bound from "EnergyMaintenance:Evaluation".</summary>
public sealed class EnergyEvaluationSettings
{
    public int IntervalMinutes { get; set; } = 60;
    /// <summary>Power above which equipment counts as running outside opening hours.</summary>
    public double StandbyThresholdKw { get; set; } = 0.3;
    /// <summary>Off-hours consumption of the last 24 h below this is not reported.</summary>
    public double MinimumOffHoursKwh { get; set; } = 0.5;
    public int MaintenanceLookbackDays { get; set; } = 14;
    /// <summary>Recent window scanned for consumption outside opening hours that raises UNUSUAL_CONSUMPTION alerts.</summary>
    public int UnusualConsumptionLookbackMinutes { get; set; } = 120;
    /// <summary>Readings an off-hours episode needs before it raises an alert (filters single spikes).</summary>
    public int UnusualConsumptionMinSamples { get; set; } = 2;
}

/// <summary>
///     Scheduled evaluations that publish automation events (n8n): budget threshold (energy.budget.threshold_reached),
///     off-hours consumption (energy.offhours.detected) and predictive maintenance (maintenance.recommended).
///     Each finding is emitted once per period (month and status, day, ISO week) thanks to <see cref="EvaluationNotice"/>.
/// </summary>
public sealed class EnergyEvaluationService(IStoreAccessFacade stores, EnergyPlanningQueryService queries,
    Domain.Repositories.IEnergyPlanningRepository planning, IEvaluationNoticeRepository notices, IWebhookEventPublisher webhooks,
    IOptions<EnergyEvaluationSettings> settings, ILogger<EnergyEvaluationService> logger,
    AlertManagement.Interfaces.ACL.IAlertIntakeFacade? alerts = null)
{
    private const int PageSize = 200;

    public async Task<int> EvaluateAll(DateTime nowUtc, CancellationToken ct)
    {
        var emitted = 0;
        for (var skip = 0; ; skip += PageSize)
        {
            var page = await stores.ListAllStores(skip, PageSize, ct);
            foreach (var store in page)
            {
                try { emitted += await EvaluateStore(store, nowUtc, ct); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "[Evaluation] Store {StoreId} could not be evaluated", store.StoreId);
                }
            }
            if (page.Count < PageSize) return emitted;
        }
    }

    public async Task<int> EvaluateStore(StoreOwnership store, DateTime nowUtc, CancellationToken ct)
    {
        var emitted = 0;
        emitted += await Budget(store, nowUtc, ct);
        emitted += await OffHours(store, nowUtc, ct);
        emitted += await Maintenance(store, nowUtc, ct);
        var unusual = await UnusualConsumption(store, nowUtc, ct);
        if (emitted > 0 || unusual) await notices.Save(ct);
        if (unusual && alerts != null) await alerts.PublishCommitted(ct);
        return emitted;
    }

    /// <summary>
    ///     Equipment drawing more than the standby power outside the store's opening hours (recent window) gets an
    ///     UNUSUAL_CONSUMPTION alert (non-critical). One episode opens one alert; while that alert is active, later episodes are
    ///     counted as repeat detections of it. Stores without opening hours are skipped.
    /// </summary>
    /// <returns>True when alerts were staged or updated (the caller saves and publishes).</returns>
    public async Task<bool> UnusualConsumption(StoreOwnership store, DateTime nowUtc, CancellationToken ct)
    {
        if (alerts == null || (await planning.OpeningHours(store.StoreId, ct)).Count == 0) return false;
        var from = nowUtc.AddMinutes(-Math.Clamp(settings.Value.UnusualConsumptionLookbackMinutes, 10, 24 * 60));
        var report = await queries.Handle(new GetOffHoursConsumptionQuery(store.OwnerUserId, store.StoreId, from, nowUtc,
            settings.Value.StandbyThresholdKw), ct);
        var touched = false;
        foreach (var episode in report.Episodes.Where(e => e.SampleCount >= Math.Max(1, settings.Value.UnusualConsumptionMinSamples))
                     .OrderBy(e => e.StartUtc))
        {
            await alerts.StageRule(new AlertManagement.Interfaces.ACL.RuleAnomaly(
                $"unusual-consumption:{episode.EquipmentId}:{episode.StartUtc.Ticks}", episode.EquipmentId, store.OwnerUserId,
                AnomalyTypes.UnusualConsumption, "Medium", nowUtc, UsesDefaultThresholds: false, FoldIntoActive: true), ct);
            touched = true;
        }
        return touched;
    }

    private async Task<int> Budget(StoreOwnership store, DateTime nowUtc, CancellationToken ct)
    {
        if (await planning.Budget(store.StoreId, nowUtc.Year, nowUtc.Month, ct) == null) return 0;
        var status = await queries.Handle(new GetBudgetStatusQuery(store.OwnerUserId, store.StoreId, null, null), ct);
        if (!status.IsWarning) return 0;
        var key = $"{status.Year:D4}-{status.Month:D2}:{status.Status}";
        if (await notices.Exists(store.StoreId, EvaluationNotice.Budget, key, ct)) return 0;
        notices.Add(EvaluationNotice.Record(store.StoreId, EvaluationNotice.Budget, key, nowUtc));
        webhooks.Enqueue(WebhookEvents.BudgetThresholdReached, store.StoreId, new
        {
            storeId = store.StoreId, storeName = store.Name, status.Year, status.Month, status.Status, status.TargetKWh,
            status.AlertThresholdPercentage, status.ConsumedKwh, status.ConsumedPercentage, status.ProjectedKwh, status.ProjectedPercentage,
            evaluatedAtUtc = nowUtc
        });
        return 1;
    }

    private async Task<int> OffHours(StoreOwnership store, DateTime nowUtc, CancellationToken ct)
    {
        if ((await planning.OpeningHours(store.StoreId, ct)).Count == 0) return 0;
        var day = DateOnly.FromDateTime(nowUtc.AddDays(-1));
        var key = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (await notices.Exists(store.StoreId, EvaluationNotice.OffHours, key, ct)) return 0;
        var from = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var report = await queries.Handle(new GetOffHoursConsumptionQuery(store.OwnerUserId, store.StoreId, from, from.AddDays(1),
            settings.Value.StandbyThresholdKw), ct);
        if (report.Episodes.Count == 0 || report.TotalKwh < settings.Value.MinimumOffHoursKwh) return 0;
        notices.Add(EvaluationNotice.Record(store.StoreId, EvaluationNotice.OffHours, key, nowUtc));
        webhooks.Enqueue(WebhookEvents.OffHoursDetected, store.StoreId, new
        {
            storeId = store.StoreId, storeName = store.Name, day = key, report.TotalKwh, report.TotalCost, report.Currency,
            report.StandbyThresholdKw, equipment = report.Equipment, episodes = report.Episodes.Take(20).ToList()
        });
        return 1;
    }

    private async Task<int> Maintenance(StoreOwnership store, DateTime nowUtc, CancellationToken ct)
    {
        var result = await queries.Handle(new GetMaintenancePredictionsQuery(store.OwnerUserId, store.StoreId,
            Math.Clamp(settings.Value.MaintenanceLookbackDays, 3, 31)), ct);
        var week = ISOWeek.GetYear(nowUtc) + "-W" + ISOWeek.GetWeekOfYear(nowUtc).ToString("D2", CultureInfo.InvariantCulture);
        var emitted = 0;
        foreach (var p in result.Predictions.Where(p => p.Findings.Count > 0))
        {
            var key = $"{p.EquipmentId}:{p.Severity}:{week}";
            if (await notices.Exists(store.StoreId, EvaluationNotice.Maintenance, key, ct)) continue;
            notices.Add(EvaluationNotice.Record(store.StoreId, EvaluationNotice.Maintenance, key, nowUtc));
            webhooks.Enqueue(WebhookEvents.MaintenanceRecommended, store.StoreId, new
            {
                storeId = store.StoreId, storeName = store.Name, p.EquipmentId, p.EquipmentName, p.Severity, p.Findings,
                p.DaysToPowerFactorLimit, p.RecommendedWindow, evaluatedAtUtc = nowUtc
            });
            emitted++;
        }
        return emitted;
    }
}
