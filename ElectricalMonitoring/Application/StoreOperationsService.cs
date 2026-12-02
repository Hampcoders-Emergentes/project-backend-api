using Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.ACL;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.Entities;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Repositories;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Application;

public sealed record GetEquipmentRiskLevelQuery(UserId Actor, string StoreId, string AreaId, string EquipmentId);
public sealed record GetStoreElectricalGridStatusQuery(UserId Actor, string StoreId);
public sealed record GetSensorsConnectivityQuery(UserId Actor, string StoreId);


/// <param name="OperationalState">UNMONITORED, UNKNOWN, STALE, NORMAL or ANOMALY (same vocabulary as the dashboard).</param>
/// <param name="RiskLevel">SAFE, WARNING, CRITICAL_RISK, DISCONNECTED or UNKNOWN.</param>
/// <param name="Reasons">English explanation, kept for clients that do not translate.</param>
/// <param name="ReasonDetails">The same reasons as stable codes with their values, in the same order, for translation.</param>
public sealed record EquipmentRiskResource(string EquipmentId, string Name, string AreaId, string AreaName, string RiskLevel,
    string OperationalState, IReadOnlyList<string> Reasons, int OpenCriticalAlerts, int OpenNonCriticalAlerts,
    ElectricalReadingResource? LastReading, DateTime EvaluatedAtUtc, IReadOnlyList<RiskReasonResource>? ReasonDetails = null);

/// <param name="Code">One of <see cref="RiskReasonCodes"/>.</param>
/// <param name="Values">Interpolation values (numbers formatted with a dot), e.g. value and limit.</param>
public sealed record RiskReasonResource(string Code, IReadOnlyDictionary<string, string> Values);

/// <param name="TemperatureCelsius">Equipment temperature of the latest fresh reading; null without a temperature probe or fresh data.</param>
public sealed record GridEquipmentResource(string EquipmentId, string Name, string AreaId, string AreaName, string RiskLevel,
    string OperationalState, ElectricalReadingResource? LastReading, float? TemperatureCelsius = null);

/// <param name="Status">NORMAL, WARNING, CRITICAL or NO_DATA, derived from the worst equipment risk.</param>
/// <param name="TotalActivePowerKw">Sum over equipment reporting fresh data.</param>
public sealed record StoreElectricalGridStatusResource(string StoreId, DateTime GeneratedAtUtc, string Status,
    int TotalEquipment, int ReportingEquipment, double TotalActivePowerKw, double TotalCurrentAmps,
    double? AverageVoltage, double? MinVoltage, double? MaxVoltage, double? AveragePowerFactor, double? AverageFrequency,
    double? MaxLeakageCurrentAmps, IReadOnlyDictionary<string, int> RiskLevelCounts, IReadOnlyList<GridEquipmentResource> Equipment);

/// <param name="Status">CONNECTED while the device's heartbeats keep it ONLINE; DISCONNECTED once it has been silent for
/// longer than the offline window (IoT:OfflineAfterSeconds, 30 s by default) or has never been seen.</param>
/// <param name="LastTelemetryReceivedAtUtc">Last heartbeat: the latest authenticated request from the device (readings included).</param>
public sealed record SensorConnectivityResource(string SensorId, string SerialNumber, string EquipmentId,
    string EquipmentName, string AreaId, string AreaName, string Status, DateTime? LastTelemetryReceivedAtUtc,
    DateTime? LastReadingCapturedAtUtc, long? SecondsSinceLastTelemetry, int DisconnectionThresholdMin, DateTime LinkedAtUtc);

public sealed record StoreSensorsConnectivityResource(string StoreId, DateTime GeneratedAtUtc, int TotalSensors, int Connected,
    int Disconnected, DateTime? LastEdgeSyncAtUtc, IReadOnlyList<SensorConnectivityResource> Sensors);

/// <summary>Live operational views of a store: per-equipment risk, electrical grid status and sensor supervision.</summary>
public sealed class StoreOperationsService(IStoreAccessFacade access, IStoreDashboardReadRepository readRepository,
    IStoreAlertSummaryPort alertSummary)
{
    public async Task<EquipmentRiskResource> Handle(GetEquipmentRiskLevelQuery query, CancellationToken ct)
    {
        await access.RequireEquipment(query.Actor, query.StoreId, query.AreaId, query.EquipmentId, ct);
        var row = (await readRepository.LiveEquipment(query.Actor, query.StoreId, ct)).SingleOrDefault(e => e.EquipmentId == query.EquipmentId)
                  ?? throw new HierarchyNotFoundException();
        var alerts = await alertSummary.OpenAlertCountsByEquipment(query.Actor, query.StoreId, ct);
        alerts.TryGetValue(row.EquipmentId, out var counts);
        var now = DateTime.UtcNow;
        var risk = Assess(row, counts, now);
        return new(row.EquipmentId, row.Name, row.AreaId, row.AreaName, risk.Level, State(row, now), risk.Reasons,
            counts?.Critical ?? 0, counts?.NonCritical ?? 0, Reading(row.Last), now,
            risk.Details.Select(d => new RiskReasonResource(d.Code, d.Values)).ToArray());
    }

    public async Task<StoreElectricalGridStatusResource> Handle(GetStoreElectricalGridStatusQuery query, CancellationToken ct)
    {
        await access.RequireStore(query.Actor, query.StoreId, ct);
        var rows = await readRepository.LiveEquipment(query.Actor, query.StoreId, ct);
        var alerts = await alertSummary.OpenAlertCountsByEquipment(query.Actor, query.StoreId, ct);
        var now = DateTime.UtcNow;
        var equipment = rows.Select(r =>
        {
            alerts.TryGetValue(r.EquipmentId, out var counts);
            return (Row: r, Risk: Assess(r, counts, now).Level);
        }).ToList();
        // Aggregates only use fresh data: a disconnected sensor's last value is not the current state of the grid.
        var fresh = equipment.Where(e => e.Row.Last != null && e.Risk != EquipmentRiskLevel.Disconnected).Select(e => e.Row.Last!).ToList();
        var counts = new[] { EquipmentRiskLevel.Safe, EquipmentRiskLevel.Warning, EquipmentRiskLevel.CriticalRisk,
                EquipmentRiskLevel.Disconnected, EquipmentRiskLevel.Unknown }
            .ToDictionary(level => level, level => equipment.Count(e => e.Risk == level));
        var status = GridStatusOf(equipment.Select(e => e.Risk).ToList());
        return new(query.StoreId, now, status, equipment.Count, fresh.Count,
            Math.Round(fresh.Sum(ActiveKw), 4), Math.Round(fresh.Sum(s => (double)s.Current), 3),
            Average(fresh, s => s.Voltage), fresh.Count == 0 ? null : fresh.Min(s => (double)s.Voltage),
            fresh.Count == 0 ? null : fresh.Max(s => (double)s.Voltage), Average(fresh, s => s.PowerFactor),
            Average(fresh, s => s.Frequency),
            fresh.Any(s => s.LeakageCurrentAmps != null) ? fresh.Max(s => (double?)s.LeakageCurrentAmps) : null,
            counts,
            equipment.OrderByDescending(e => EquipmentRiskLevel.Rank(e.Risk)).ThenBy(e => e.Row.AreaName, StringComparer.Ordinal)
                .ThenBy(e => e.Row.Name, StringComparer.Ordinal)
                .Select(e => new GridEquipmentResource(e.Row.EquipmentId, e.Row.Name, e.Row.AreaId, e.Row.AreaName, e.Risk,
                    State(e.Row, now), Reading(e.Row.Last),
                    e.Risk == EquipmentRiskLevel.Disconnected ? null : e.Row.Last?.TemperatureCelsius)).ToList());
    }

    public async Task<StoreSensorsConnectivityResource> Handle(GetSensorsConnectivityQuery query, CancellationToken ct)
    {
        var store = await access.RequireStore(query.Actor, query.StoreId, ct);
        var rows = await readRepository.LiveEquipment(query.Actor, query.StoreId, ct);
        var now = DateTime.UtcNow;
        var sensors = rows.Where(r => r.Sensor != null).Select(r =>
        {
            var threshold = r.Thresholds.DisconnectionThresholdMin;
            var connected = r.Sensor!.DeviceConnectionState == Hampcoders.Electrolink.API.IoTDevices.Domain.Model.DeviceConnectionState.Online;
            var lastHeartbeat = r.Sensor.DeviceLastSeenAtUtc ?? r.LastReceivedAtUtc;
            return new SensorConnectivityResource(r.Sensor.DeviceId, r.Sensor.SerialNumber, r.EquipmentId,
                r.Name, r.AreaId, r.AreaName, connected ? "CONNECTED" : "DISCONNECTED", lastHeartbeat, r.Last?.CapturedAtUtc,
                lastHeartbeat == null ? null : (long)Math.Max(0, (now - lastHeartbeat.Value).TotalSeconds),
                threshold, r.Sensor.LinkedAtUtc);
        }).OrderBy(s => s.Status == "CONNECTED" ? 1 : 0).ThenBy(s => s.AreaName, StringComparer.Ordinal)
            .ThenBy(s => s.EquipmentName, StringComparer.Ordinal).ToList();
        return new(query.StoreId, now, sensors.Count, sensors.Count(s => s.Status == "CONNECTED"),
            sensors.Count(s => s.Status == "DISCONNECTED"), store.LastSyncAtUtc, sensors);
    }

    /// <summary>Active alerts of the whole store (the caller has authorized the store).</summary>
    public async Task<EquipmentAlertCounts> ActiveAlertTotals(UserId actor, string storeId, CancellationToken ct)
    {
        var counts = await alertSummary.OpenAlertCountsByEquipment(actor, storeId, ct);
        return new(counts.Values.Sum(c => c.Critical), counts.Values.Sum(c => c.NonCritical));
    }

    /// <summary>NORMAL, WARNING, CRITICAL or NO_DATA from the equipment risk levels.</summary>
    internal static string GridStatusOf(IReadOnlyCollection<string> risks) =>
        risks.Count == 0 || risks.All(r => r == EquipmentRiskLevel.Unknown) ? "NO_DATA"
        : risks.Any(r => r == EquipmentRiskLevel.CriticalRisk) ? "CRITICAL"
        : risks.Any(r => r == EquipmentRiskLevel.Warning || r == EquipmentRiskLevel.Disconnected) ? "WARNING" : "NORMAL";

    internal static EquipmentRiskAssessment Assess(EquipmentLiveRow row, EquipmentAlertCounts? counts, DateTime now) =>
        EquipmentRiskPolicy.Evaluate(new EquipmentRiskInput(row.Sensor != null, row.Thresholds, row.Last,
            counts?.Critical ?? 0, counts?.NonCritical ?? 0), now);

    internal static string State(EquipmentLiveRow row, DateTime now) =>
        row.Sensor == null ? "UNMONITORED"
        : row.Last == null ? "UNKNOWN"
        : now - row.Last.CapturedAtUtc > TimeSpan.FromMinutes(row.Thresholds.DisconnectionThresholdMin) ? "STALE"
        : row.Last.AnomalyType == null ? "NORMAL" : "ANOMALY";

    // Same formula as the Processing reading model: kW = V * A / 1000 * power factor.
    private static double ActiveKw(EquipmentElectricalSnapshot s) => (double)s.Voltage * s.Current / 1000.0 * s.PowerFactor;

    private static double? Average(IReadOnlyCollection<EquipmentElectricalSnapshot> samples, Func<EquipmentElectricalSnapshot, float> value) =>
        samples.Count == 0 ? null : Math.Round(samples.Average(s => (double)value(s)), 3);

    internal static ElectricalReadingResource? Reading(EquipmentElectricalSnapshot? s) => s == null ? null
        : new(s.CapturedAtUtc, s.Voltage, s.Current, s.PowerFactor, s.Frequency, Math.Round(ActiveKw(s), 4), s.LeakageCurrentAmps,
            s.AnomalyType, s.AnomalySeverity, s.RelativeHumidityPercent, s.PanelSurfaceMoistureDetected, s.TemperatureCelsius);
}
