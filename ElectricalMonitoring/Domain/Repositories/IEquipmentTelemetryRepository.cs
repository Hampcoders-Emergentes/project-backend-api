using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Repositories;

/// <summary>An active binding and how long its sensor has been silent (for the connection-loss rule).</summary>
public sealed record BindingSilenceRow(string BindingId, string EquipmentId, UserId OwnerUserId, DateTime LinkedAtUtc,
    DateTime? LastCapturedAtUtc, int DisconnectionThresholdMin, bool UsesDefaultThresholds);

/// <summary>Database aggregate of one bucket, keyed by its zero-based index from the start of the range.</summary>
public sealed record SeriesBucketRow(long Index, int Count, DateTime LastCapturedAtUtc, int AnomalyCount, string? AnomalyType,
    float VoltageAvg, float VoltageMin, float VoltageMax, float CurrentAvg, float CurrentMin, float CurrentMax,
    float PowerFactorAvg, float PowerFactorMin, float PowerFactorMax, float FrequencyAvg, float FrequencyMin, float FrequencyMax,
    float? TemperatureAvg, float? TemperatureMin, float? TemperatureMax);

public sealed record PowerSampleRow(string EquipmentId, DateTime CapturedAtUtc, float Voltage, float Current, float PowerFactor);

public interface IEquipmentTelemetryRepository
{
    Task<EquipmentDeviceBinding?> ByEquipment(string equipmentId, CancellationToken ct);
    Task<EquipmentDeviceBinding?> ByDevice(string deviceId, CancellationToken ct);
    /// <summary>Active binding of the equipment, tracked for an update (unbind), or null.</summary>
    Task<EquipmentDeviceBinding?> TrackActiveByEquipment(string equipmentId, CancellationToken ct);
    /// <summary>Persisted thresholds of the equipment (the single source for anomaly evaluation).</summary>
    Task<ThresholdConfig> ThresholdsOf(string equipmentId, CancellationToken ct);
    /// <summary>True while the equipment's thresholds are the system defaults (never saved by a manager).</summary>
    Task<bool> UsesDefaultThresholds(string equipmentId, CancellationToken ct);
    /// <summary>Every active sensor binding with the capture time of its latest reading and its disconnection window.</summary>
    Task<List<BindingSilenceRow>> ActiveBindingSilence(CancellationToken ct);
    Task<EquipmentMeasurement?> FindReading(string bindingId, string readingId, CancellationToken ct);
    Task<List<EquipmentMeasurement>> Recent(string bindingId, CancellationToken ct);
    Task<(List<EquipmentMeasurement> Rows, int Total)> History(Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects.UserId actor,
        string storeId, string areaId, string equipmentId, DateTime fromUtc, DateTime toUtc, int skip, int take, CancellationToken ct);
    /// <summary>
    ///     Readings of the equipment (every binding it ever had, owned by the actor) in [fromUtc, toUtc) aggregated into
    ///     buckets of <paramref name="bucketSeconds"/> by one grouped query. Empty buckets are not returned.
    /// </summary>
    Task<List<SeriesBucketRow>> Series(Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects.UserId actor, string equipmentId,
        DateTime fromUtc, DateTime toUtc, int bucketSeconds, CancellationToken ct);
    /// <summary>All stored samples of a store's equipment in [fromUtc, toUtc), by equipment then capture time.</summary>
    /// <param name="equipmentId">Optional: limit the samples to one equipment of the store.</param>
    Task<List<PowerSampleRow>> PowerSamples(Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects.UserId actor, string storeId,
        DateTime fromUtc, DateTime toUtc, CancellationToken ct, string? equipmentId = null);
    /// <summary>Stored readings of the binding among the given reading IDs (one query, for batch idempotency).</summary>
    Task<List<EquipmentMeasurement>> FindReadings(string bindingId, IReadOnlyCollection<string> readingIds, CancellationToken ct);
    /// <summary>Records that the stores containing these equipment just completed an offline batch synchronization.</summary>
    Task MarkStoresSynchronized(IReadOnlyCollection<string> equipmentIds, DateTime atUtc, CancellationToken ct);
    void Add(EquipmentDeviceBinding binding);
    void Add(EquipmentMeasurement reading);
    Task Save(CancellationToken ct);
}
