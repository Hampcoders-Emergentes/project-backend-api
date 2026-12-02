using Hampcoders.Electrolink.API.Shared.Application.Auditing;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Hampcoders.Electrolink.API.AlertManagement.Interfaces.ACL;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Services;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.REST.Resources;
namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Application;

public sealed record DeviceBindingResource(string Id, string EquipmentId, string DeviceId, string SerialNumber, DateTime LinkedAtUtc);
public sealed record EquipmentMeasurementResource(string ReadingId, DateTime CapturedAtUtc, DateTime ReceivedAtUtc,
    string TimestampBasis, float Voltage, float Current, float PowerFactor, float Frequency, string Source,
    float ActivePowerKw, string? DetectedAnomalyType, string? DetectedSeverity, float? LeakageCurrentAmps,
    float? RelativeHumidityPercent, bool? PanelSurfaceMoistureDetected, float? TemperatureCelsius = null);
/// <summary>One reading sent by an authenticated device (live, or replayed after a connection loss).</summary>
public sealed record DeviceReadingInput(string ReadingId, DateTime Timestamp, float Voltage, float Current,
    float PowerFactor, float Frequency, string Source, float? LeakageCurrentAmps, float? RelativeHumidityPercent = null,
    bool? PanelSurfaceMoistureDetected = null, float? TemperatureCelsius = null);

/// <summary>Reading source names stored with each measurement.</summary>
public static class ReadingSources
{
    public const string Live = nameof(EReadingSource.EdgeDevice);
    public const string Replay = nameof(EReadingSource.EdgeBufferReplay);
}

/// <param name="Status">ACCEPTED, DUPLICATE, CONFLICT or REJECTED.</param>
public sealed record ReadingOutcome(string ReadingId, string Status, string? Reason)
{
    public const string Accepted = "ACCEPTED";
    public const string Duplicate = "DUPLICATE";
    public const string Conflict = "CONFLICT";
    public const string Rejected = "REJECTED";
}

public sealed record EquipmentTelemetryResource(string EquipmentId, string State, DeviceBindingResource? Binding,
    EquipmentMeasurementResource? LastMeasurement);

public sealed class EquipmentTelemetryService(IStoreAccessFacade access, IEquipmentTelemetryRepository repository,
    IDeviceLinkAuthority authority, IAlertIntakeFacade alerts, IAuditTrail? audit = null, ITelemetryBroadcastPort? broadcast = null)
{
    public async Task<DeviceBindingResource> Link(UserId actor, string storeId, string areaId, string equipmentId,
        string deviceId, CancellationToken ct)
    {
        var equipment = await access.RequireEquipment(actor, storeId, areaId, equipmentId, ct);
        var device = await authority.Verify(actor, deviceId, ct);
        // A device registered to another store cannot monitor this store's equipment.
        if (device == null || device.StoreId != storeId) throw new EquipmentAccessException();
        if (await repository.ByEquipment(equipmentId, ct) != null || await repository.ByDevice(device.DeviceId, ct) != null)
            throw new EquipmentConflictException();
        var link = EquipmentDeviceBinding.Link(equipmentId, actor, device.DeviceId, device.SerialNumber);
        repository.Add(link); await repository.Save(ct);
        audit?.Record(new AuditEvent(AuditEventTypes.SensorBound, AuditCategories.Configuration,
            $"Sensor {device.SerialNumber} linked to {equipment.Name}", "Equipment", equipmentId, equipment.Name,
            new AuditChangeSet().Add("sensor", (string?)null, device.SerialNumber).ToDictionaryOrNull(), storeId));
        return Resource(link);
    }
    /// <summary>
    ///     Unbinds the sensor from the equipment, whatever the sensor's state (also a decommissioned one), so it can be replaced.
    ///     The measurement history stays. Both the equipment and the sensor can be bound again afterwards.
    /// </summary>
    public async Task Unlink(UserId actor, string storeId, string areaId, string equipmentId, CancellationToken ct)
    {
        var equipment = await access.RequireEquipment(actor, storeId, areaId, equipmentId, ct);
        var link = await repository.TrackActiveByEquipment(equipmentId, ct)
                   ?? throw new StateConflictException("The equipment has no sensor bound.", ErrorCodes.SensorNotBound);
        link.Unlink(DateTime.UtcNow);
        await repository.Save(ct);
        audit?.Record(new AuditEvent(AuditEventTypes.SensorUnbound, AuditCategories.Configuration,
            $"Sensor {link.SerialNumber} unlinked from {equipment.Name}", "Equipment", equipmentId, equipment.Name,
            new AuditChangeSet().Add("sensor", link.SerialNumber, (string?)null).ToDictionaryOrNull(), storeId));
    }
    public async Task<DeviceBindingResource> GetBinding(UserId actor, string storeId, string areaId, string equipmentId, CancellationToken ct)
    {
        await access.RequireEquipment(actor, storeId, areaId, equipmentId, ct);
        return Resource(await repository.ByEquipment(equipmentId, ct) ?? throw new HierarchyNotFoundException());
    }
    public async Task<EquipmentTelemetryResource> GetState(UserId actor, string storeId, string areaId, string equipmentId, CancellationToken ct)
    {
        await access.RequireEquipment(actor, storeId, areaId, equipmentId, ct);
        var link = await repository.ByEquipment(equipmentId, ct);
        var last = link == null ? null : (await repository.Recent(link.Id, ct)).FirstOrDefault();
        var thresholds = link == null ? null : await repository.ThresholdsOf(equipmentId, ct);
        var verified = link != null && Verified(link, await authority.Verify(link.OwnerUserId, link.DeviceId, ct));
        var state = last == null ? "UNKNOWN" : !verified ? "DEVICE_UNVERIFIED" : DateTime.UtcNow - last.CapturedAtUtc > TimeSpan.FromMinutes(thresholds!.DisconnectionThresholdMin)
            ? "STALE" : last.AnomalyType == null ? "NORMAL" : "ANOMALY";
        return new(equipmentId, state, link == null ? null : Resource(link), last == null ? null : new(last.ReadingId,
            last.CapturedAtUtc, last.ReceivedAtUtc, last.TimestampBasis, last.Voltage, last.Current, last.PowerFactor,
            last.Frequency, last.Source, last.AsReading().ActivePowerKw, last.AnomalyType, last.Severity, last.LeakageCurrentAmps,
            last.RelativeHumidityPercent, last.PanelSurfaceMoistureDetected, last.TemperatureCelsius));
    }
    public async Task<PagedResult<MeasurementHistoryResource>> GetHistory(UserId actor, string storeId, string areaId,
        string equipmentId, MeasurementHistoryQuery query, CancellationToken ct)
    {
        await access.RequireEquipment(actor, storeId, areaId, equipmentId, ct);
        // Stored history is authorized by equipment ancestry, independently of current ingestion eligibility.
        var (rows, total) = await repository.History(actor, storeId, areaId, equipmentId, query.FromUtc, query.ToUtc,
            query.Offset, query.PageSize, ct);
        return PagedResult<MeasurementHistoryResource>.Of(rows.Select(r => new MeasurementHistoryResource(r.ReadingId, r.CapturedAtUtc,
            r.ReceivedAtUtc, r.TimestampBasis, r.Voltage, r.Current, r.PowerFactor, r.Frequency, r.Source,
            r.AnomalyType, r.Severity)).ToArray(), query.Page, query.PageSize, total);
    }
    public async Task<MeasurementSeriesResource> GetSeries(UserId actor, string storeId, string areaId, string equipmentId,
        MeasurementSeriesQuery query, CancellationToken ct)
    {
        await access.RequireEquipment(actor, storeId, areaId, equipmentId, ct);
        var rows = await repository.Series(actor, equipmentId, query.FromUtc, query.ToUtc, query.BucketSeconds, ct);
        var step = TimeSpan.FromSeconds(query.BucketSeconds);
        var buckets = rows.Select(r => new MeasurementSeriesBucketResource(
            DateTime.SpecifyKind(query.FromUtc + step * r.Index, DateTimeKind.Utc), r.LastCapturedAtUtc, r.Count, r.AnomalyCount,
            r.AnomalyType, new(r.VoltageAvg, r.VoltageMin, r.VoltageMax), new(r.CurrentAvg, r.CurrentMin, r.CurrentMax),
            new(r.PowerFactorAvg, r.PowerFactorMin, r.PowerFactorMax), new(r.FrequencyAvg, r.FrequencyMin, r.FrequencyMax),
            r.TemperatureAvg is { } avg && r.TemperatureMin is { } min && r.TemperatureMax is { } max ? new SeriesStat(avg, min, max) : null))
            .ToArray();
        return new(query.FromUtc, query.ToUtc, query.BucketSeconds, rows.Sum(r => r.Count), buckets);
    }
    private static bool Verified(EquipmentDeviceBinding link, AuthorizedDevice? device) =>
        device != null && device.SerialNumber == link.SerialNumber;
    /// <summary>The binding of an authenticated device, re-checked against the registry on every call.</summary>
    private async Task<EquipmentDeviceBinding> MachineLink(string deviceId, CancellationToken ct) => (await VerifiedMachineLink(deviceId, ct)).Link;
    /// <summary>The binding plus the store of its verified device (the realtime group the reading is announced to).</summary>
    private async Task<(EquipmentDeviceBinding Link, string StoreId)> VerifiedMachineLink(string deviceId, CancellationToken ct)
    {
        var link = await repository.ByDevice(deviceId, ct) ?? throw new DeviceNotLinkedException();
        var device = await authority.Verify(link.OwnerUserId, link.DeviceId, ct);
        if (!Verified(link, device)) throw new EquipmentAccessException();
        return (link, device!.StoreId);
    }
    /// <summary>Stores one live reading and evaluates it. Returns ACCEPTED, or DUPLICATE for an identical resend.</summary>
    public async Task<string> Ingest(string deviceId, DeviceReadingInput input, CancellationToken ct)
    {
        var (link, storeId) = await VerifiedMachineLink(deviceId, ct);
        var thresholds = await repository.ThresholdsOf(link.EquipmentId, ct);
        var reading = EquipmentMeasurement.Capture(link, input.ReadingId, input.Timestamp, input.Voltage, input.Current,
            input.PowerFactor, input.Frequency, input.Source, DateTime.UtcNow, input.LeakageCurrentAmps, input.RelativeHumidityPercent,
            input.PanelSurfaceMoistureDetected, input.TemperatureCelsius);
        var existing = await repository.FindReading(link.Id, input.ReadingId, ct);
        if (existing != null) { if (!existing.SamePayload(reading)) throw new EquipmentConflictException(); return ReadingOutcome.Duplicate; }
        var live = DateTime.UtcNow - reading.CapturedAtUtc <= TimeSpan.FromMinutes(thresholds.DisconnectionThresholdMin);
        if (live)
        {
            var window = (await repository.Recent(link.Id, ct)).Where(r => r.CapturedAtUtc <= reading.CapturedAtUtc)
                .Take(119).Select(r => r.AsReading()).Append(reading.AsReading()).ToArray();
            var detection = Evaluate(ElectricalAnomalyRules.Detect(reading.AsReading(), window, thresholds, reading.LeakageCurrentAmps),
                reading, thresholds);
            reading.RecordDetection(detection?.Type, detection?.Severity.ToString());
            if (detection != null)
                await alerts.Stage(new(link.Id, reading.ReadingId, link.EquipmentId, link.OwnerUserId,
                    reading.AnomalyType!, reading.Severity!, reading.CapturedAtUtc, reading.ReceivedAtUtc,
                    await repository.UsesDefaultThresholds(link.EquipmentId, ct)), ct);
        }
        repository.Add(reading); await repository.Save(ct);
        // The measurement and its alert are committed; only now may subscribers be told about the alert.
        await alerts.PublishCommitted(ct);
        // Only live readings are announced: a late reading is history, and the realtime view must not go back in time.
        if (live && broadcast != null)
            await broadcast.PublishAsync(storeId, new(link.EquipmentId, new EquipmentMeasurementResource(reading.ReadingId,
                reading.CapturedAtUtc, reading.ReceivedAtUtc, reading.TimestampBasis, reading.Voltage, reading.Current,
                reading.PowerFactor, reading.Frequency, reading.Source, reading.AsReading().ActivePowerKw, reading.AnomalyType,
                reading.Severity, reading.LeakageCurrentAmps, reading.RelativeHumidityPercent, reading.PanelSurfaceMoistureDetected,
                reading.TemperatureCelsius)), ct);
        return ReadingOutcome.Accepted;
    }

    /// <summary>
    ///     Replays readings buffered by a device during a connection loss. Readings keep their original capture time and
    ///     are idempotent per (sensor, readingId): a resent identical reading is a DUPLICATE, a resent reading with
    ///     different values is a CONFLICT. Accepted readings are committed in one transaction, then the store records
    ///     the synchronization time.
    /// </summary>
    public async Task<IReadOnlyList<ReadingOutcome>> IngestBatch(string deviceId, IReadOnlyList<DeviceReadingInput> inputs, CancellationToken ct)
    {
        var outcomes = new ReadingOutcome[inputs.Count];
        var now = DateTime.UtcNow;
        var link = await MachineLink(deviceId, ct);
        var indexed = inputs.Select((input, index) => (input, index)).ToList();
        var thresholds = await repository.ThresholdsOf(link.EquipmentId, ct);
        var ids = indexed.Select(x => x.input.ReadingId).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        var stored = (await repository.FindReadings(link.Id, ids, ct)).ToDictionary(r => r.ReadingId, StringComparer.Ordinal);
        var window = (await repository.Recent(link.Id, ct)).Select(r => r.AsReading()).ToList();
        var accepted = new Dictionary<string, EquipmentMeasurement>(StringComparer.Ordinal);
        var synchronized = false;
        bool? usesDefault = null;
        // Chronological order so window-based rules see the same history they would have seen live.
        foreach (var (input, index) in indexed.OrderBy(x => x.input.Timestamp).ThenBy(x => x.input.ReadingId, StringComparer.Ordinal))
        {
            EquipmentMeasurement reading;
            try
            {
                reading = EquipmentMeasurement.Capture(link, input.ReadingId, input.Timestamp, input.Voltage, input.Current,
                    input.PowerFactor, input.Frequency, input.Source, now, input.LeakageCurrentAmps, input.RelativeHumidityPercent,
                    input.PanelSurfaceMoistureDetected, input.TemperatureCelsius);
            }
            catch (ArgumentException e) { outcomes[index] = new(input.ReadingId, ReadingOutcome.Rejected, e.Message); continue; }
            var previous = stored.GetValueOrDefault(reading.ReadingId) ?? accepted.GetValueOrDefault(reading.ReadingId);
            if (previous != null)
            {
                var same = previous.SamePayload(reading);
                synchronized |= same;
                outcomes[index] = same
                    ? new(input.ReadingId, ReadingOutcome.Duplicate, null)
                    : new(input.ReadingId, ReadingOutcome.Conflict, "A different reading with this readingId already exists.");
                continue;
            }
            var live = now - reading.CapturedAtUtc <= TimeSpan.FromMinutes(thresholds.DisconnectionThresholdMin);
            var current = reading.AsReading();
            var electrical = live
                ? ElectricalAnomalyRules.Detect(current, window.Where(r => r.Timestamp <= current.Timestamp)
                    .OrderByDescending(r => r.Timestamp).Take(119).Append(current).ToArray(), thresholds, reading.LeakageCurrentAmps)
                // Historical readings: only rules that do not depend on the current time are meaningful.
                : ElectricalAnomalyRules.DetectInstantaneous(current, thresholds, reading.LeakageCurrentAmps);
            var detection = Evaluate(electrical, reading, thresholds);
            reading.RecordDetection(detection?.Type, detection?.Severity.ToString());
            if (detection != null)
                await alerts.Stage(new(link.Id, reading.ReadingId, link.EquipmentId, link.OwnerUserId,
                    reading.AnomalyType!, reading.Severity!, reading.CapturedAtUtc, reading.ReceivedAtUtc,
                    usesDefault ??= await repository.UsesDefaultThresholds(link.EquipmentId, ct)), ct, live);
            repository.Add(reading);
            accepted[reading.ReadingId] = reading;
            window.Add(current);
            synchronized = true;
            outcomes[index] = new(input.ReadingId, ReadingOutcome.Accepted, null);
        }
        await repository.Save(ct);
        if (synchronized) await repository.MarkStoresSynchronized([link.EquipmentId], now, ct);
        await alerts.PublishCommitted(ct);
        return outcomes;
    }
    public async Task<DeviceThresholdResource> Thresholds(string deviceId, CancellationToken ct)
    {
        var link = await MachineLink(deviceId, ct);
        var t = await repository.ThresholdsOf(link.EquipmentId, ct);
        return new(deviceId, new(t.NormalLimitAmps, t.AlertLimitAmps, t.NominalVoltage, t.MaxConsumptionWatts,
            t.MaxCurrentAmps, t.MinPowerFactor, t.NominalFrequency, t.DisconnectionThresholdMin, t.WarningTemperatureCelsius,
            t.MaxTemperatureCelsius));
    }

    /// <summary>Most severe of the electrical, moisture and temperature findings of one reading (electrical wins ties).</summary>
    private static (string Type, EAnomalySeverity Severity)? Evaluate((EAnomalyType type, EAnomalySeverity severity)? electrical,
        EquipmentMeasurement reading, ThresholdConfig thresholds) =>
        MoistureHazardPolicy.MostSevere(
            MoistureHazardPolicy.MostSevere(electrical, MoistureHazardPolicy.Evaluate(reading.RelativeHumidityPercent, reading.PanelSurfaceMoistureDetected)),
            EquipmentTemperaturePolicy.Evaluate(reading.TemperatureCelsius, thresholds));
    private static DeviceBindingResource Resource(EquipmentDeviceBinding b) => new(b.Id, b.EquipmentId, b.DeviceId,
        b.SerialNumber, b.LinkedAtUtc);
}
