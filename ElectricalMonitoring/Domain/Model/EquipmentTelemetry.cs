using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.Entities;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;

public sealed class EquipmentDeviceBinding
{
    public string Id { get; private set; } = null!;
    public string EquipmentId { get; private set; } = null!;
    public UserId OwnerUserId { get; private set; } = null!;
    public string DeviceId { get; private set; } = null!;
    public string SerialNumber { get; private set; } = null!;
    public DateTime LinkedAtUtc { get; private set; }
    /// <summary>
    ///     When the sensor was unbound; null while the binding is active. Unbound bindings stay for their measurement history,
    ///     and the equipment and the sensor are free to be bound again (to replace a faulty or decommissioned sensor).
    /// </summary>
    public DateTime? UnlinkedAtUtc { get; private set; }
    public bool IsActive => UnlinkedAtUtc == null;
    private EquipmentDeviceBinding() { }
    public void Unlink(DateTime nowUtc)
    {
        if (UnlinkedAtUtc != null) return;
        UnlinkedAtUtc = nowUtc;
    }
    public static EquipmentDeviceBinding Link(string equipmentId, UserId actor, string deviceId, string serial) => new()
    {
        Id = "binding-" + Guid.NewGuid().ToString("N"), EquipmentId = HierarchyValue.Id(equipmentId, "equipment-"),
        OwnerUserId = actor, DeviceId = deviceId, SerialNumber = serial, LinkedAtUtc = DateTime.UtcNow
    };
}

public sealed class EquipmentMeasurement
{
    public string BindingId { get; private set; } = null!;
    public string ReadingId { get; private set; } = null!;
    public DateTime CapturedAtUtc { get; private set; }
    public DateTime ReceivedAtUtc { get; private set; }
    public string TimestampBasis { get; private set; } = null!;
    public float Voltage { get; private set; }
    public float Current { get; private set; }
    public float PowerFactor { get; private set; }
    public float Frequency { get; private set; }
    public string Source { get; private set; } = null!;
    public string? AnomalyType { get; private set; }
    public string? Severity { get; private set; }
    /// <summary>Residual (earth leakage) current in amps; null when the panel has no differential sensor.</summary>
    public float? LeakageCurrentAmps { get; private set; }
    /// <summary>Relative humidity (%) measured next to the distribution board; null when the panel has no hygrometer.</summary>
    public float? RelativeHumidityPercent { get; private set; }
    /// <summary>Water detected on the panel surface by a moisture probe; null when the panel has no probe.</summary>
    public bool? PanelSurfaceMoistureDetected { get; private set; }
    /// <summary>Equipment temperature in °C; null when the device has no temperature probe.</summary>
    public float? TemperatureCelsius { get; private set; }
    /// <summary>How far a capture time may be ahead of the server clock before the reading is rejected.</summary>
    public static readonly TimeSpan MaxFutureClockSkew = TimeSpan.FromSeconds(10);
    private EquipmentMeasurement() { }
    public static EquipmentMeasurement Capture(EquipmentDeviceBinding binding, string readingId, DateTime capturedAt,
        float voltage, float current, float powerFactor, float frequency, string source, DateTime receivedAt,
        float? leakageCurrentAmps = null, float? relativeHumidityPercent = null, bool? panelSurfaceMoistureDetected = null,
        float? temperatureCelsius = null)
    {
        if (temperatureCelsius is { } temperature && (!float.IsFinite(temperature) || temperature < -50 || temperature > 400))
            throw new ArgumentException("Temperature must be between -50 and 400 °C.");
        if (relativeHumidityPercent is { } humidity && (!float.IsFinite(humidity) || humidity < 0 || humidity > 100))
            throw new ArgumentException("Relative humidity must be between 0 and 100 percent.");
        if (!float.IsFinite(voltage) || !float.IsFinite(current) || !float.IsFinite(powerFactor) || !float.IsFinite(frequency))
            throw new ArgumentException("Measurements must be finite.");
        if (leakageCurrentAmps is { } leakage && (!float.IsFinite(leakage) || leakage < 0))
            throw new ArgumentException("Leakage current must be a finite, non-negative number.");
        if (!Enum.GetNames<EReadingSource>().Contains(source, StringComparer.Ordinal)) throw new ArgumentException("Invalid reading source.");
        if (string.IsNullOrWhiteSpace(readingId) || readingId.Length > 100) throw new ArgumentException("Invalid readingId.");
        var utc = capturedAt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(capturedAt, DateTimeKind.Utc) : capturedAt.ToUniversalTime();
        // A small lead over the server clock is device clock drift (NTP), not a reading from the future. The capture time is
        // kept as sent, so a resend of the same reading stays identical (idempotent).
        if (utc == DateTime.MinValue || utc > receivedAt + MaxFutureClockSkew)
            throw new ArgumentException($"Invalid capture time: it is more than {MaxFutureClockSkew.TotalSeconds:0} seconds ahead of the server clock.");
        // PostgreSQL timestamps retain microseconds; normalize before persistence and replay comparison.
        utc = new DateTime(utc.Ticks - utc.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);
        _ = Reading.Create(ElectricalMonitoring.Domain.Model.ValueObjects.ReadingId.From(readingId), StreamId.From(binding.Id), utc,
            voltage, current, powerFactor, frequency, Enum.Parse<EReadingSource>(source));
        return new EquipmentMeasurement { BindingId = binding.Id, ReadingId = readingId, CapturedAtUtc = utc,
            ReceivedAtUtc = receivedAt, TimestampBasis = capturedAt.Kind == DateTimeKind.Unspecified ? "EDGE_UTC_ASSUMED" : "EXPLICIT_OFFSET",
            Voltage = voltage, Current = current, PowerFactor = powerFactor, Frequency = frequency, Source = source,
            LeakageCurrentAmps = leakageCurrentAmps, RelativeHumidityPercent = relativeHumidityPercent,
            PanelSurfaceMoistureDetected = panelSurfaceMoistureDetected, TemperatureCelsius = temperatureCelsius };
    }
    public Reading AsReading() => Reading.Create(ElectricalMonitoring.Domain.Model.ValueObjects.ReadingId.From(ReadingId),
        StreamId.From(BindingId), CapturedAtUtc, Voltage, Current, PowerFactor, Frequency, Enum.Parse<EReadingSource>(Source));
    public bool SamePayload(EquipmentMeasurement other) => CapturedAtUtc == other.CapturedAtUtc && Voltage == other.Voltage
        && Current == other.Current && PowerFactor == other.PowerFactor && Frequency == other.Frequency && Source == other.Source
        && LeakageCurrentAmps == other.LeakageCurrentAmps && RelativeHumidityPercent == other.RelativeHumidityPercent
        && PanelSurfaceMoistureDetected == other.PanelSurfaceMoistureDetected && TemperatureCelsius == other.TemperatureCelsius;
    /// <summary>Stores the finding with its platform-wide code (e.g. CURRENT_LEAKAGE), the same one alerts use.</summary>
    public void RecordDetection(string? type, string? severity) { AnomalyType = AnomalyTypes.NormalizeOrNull(type); Severity = severity; }
}
