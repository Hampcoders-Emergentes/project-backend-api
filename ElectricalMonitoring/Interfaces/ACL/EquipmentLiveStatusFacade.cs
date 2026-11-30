using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.Entities;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.ACL;

public sealed record ElectricalReadingResource(DateTime CapturedAtUtc, float Voltage, float Current, float PowerFactor,
    float Frequency, double ActivePowerKw, float? LeakageCurrentAmps, string? DetectedAnomalyType, string? DetectedSeverity,
    float? RelativeHumidityPercent = null, bool? PanelSurfaceMoistureDetected = null, float? TemperatureCelsius = null);

/// <summary>Live electrical state of one equipment, as published to other contexts.</summary>
/// <param name="RiskLevel">SAFE, WARNING, CRITICAL_RISK, DISCONNECTED or UNKNOWN.</param>
/// <param name="OperationalState">UNMONITORED, UNKNOWN, STALE, NORMAL or ANOMALY.</param>
public sealed record EquipmentLiveStatus(string EquipmentId, string Name, string AreaId, string AreaName, bool HasSensor,
    string RiskLevel, string OperationalState, int OpenCriticalAlerts, int OpenNonCriticalAlerts,
    ElectricalReadingResource? LastReading, EquipmentElectricalSnapshot? Last, ThresholdConfig Thresholds,
    IReadOnlyList<string>? RiskReasons = null);

/// <param name="GridStatus">NORMAL, WARNING, CRITICAL or NO_DATA.</param>
/// <param name="Equipment">Worst risk first, then by area and name.</param>
public sealed record StoreLiveStatus(string StoreId, string GridStatus, IReadOnlyList<EquipmentLiveStatus> Equipment);

public sealed record ActiveAlertTotals(int Critical, int NonCritical);

/// <summary>
///     Public ACL of Electrical Monitoring: live risk, readings and grid status for the kitchen views of Store Assets.
///     Rows are scoped to the actor's stores; callers authorize the store themselves.
/// </summary>
public interface IEquipmentLiveStatusFacade
{
    Task<StoreLiveStatus> StoreStatus(UserId actor, string storeId, CancellationToken ct);
    Task<ActiveAlertTotals> ActiveAlerts(UserId actor, string storeId, CancellationToken ct);
}

public sealed class EquipmentLiveStatusFacade(IStoreDashboardReadRepository readRepository, IStoreAlertSummaryPort alertSummary)
    : IEquipmentLiveStatusFacade
{
    public async Task<StoreLiveStatus> StoreStatus(UserId actor, string storeId, CancellationToken ct)
    {
        var rows = await readRepository.LiveEquipment(actor, storeId, ct);
        var alerts = await alertSummary.OpenAlertCountsByEquipment(actor, storeId, ct);
        var now = DateTime.UtcNow;
        var equipment = rows.Select(r =>
        {
            alerts.TryGetValue(r.EquipmentId, out var counts);
            var risk = StoreOperationsService.Assess(r, counts, now);
            return new EquipmentLiveStatus(r.EquipmentId, r.Name, r.AreaId, r.AreaName, r.Sensor != null,
                risk.Level, StoreOperationsService.State(r, now),
                counts?.Critical ?? 0, counts?.NonCritical ?? 0, StoreOperationsService.Reading(r.Last), r.Last, r.Thresholds, risk.Reasons);
        }).OrderByDescending(e => EquipmentRiskLevel.Rank(e.RiskLevel)).ThenBy(e => e.AreaName, StringComparer.Ordinal)
            .ThenBy(e => e.Name, StringComparer.Ordinal).ToList();
        return new(storeId, StoreOperationsService.GridStatusOf(equipment.Select(e => e.RiskLevel).ToList()), equipment);
    }

    public async Task<ActiveAlertTotals> ActiveAlerts(UserId actor, string storeId, CancellationToken ct)
    {
        var counts = await alertSummary.OpenAlertCountsByEquipment(actor, storeId, ct);
        return new(counts.Values.Sum(c => c.Critical), counts.Values.Sum(c => c.NonCritical));
    }
}
