using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using System.ComponentModel.DataAnnotations;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.REST.Resources;

/// <summary>One sensor reading sent by an authenticated ESP32 (the device identity comes from its X-Device-Key).</summary>
/// <param name="ReadingId">Device-generated identifier; resending the same reading is idempotent.</param>
/// <param name="Timestamp">Capture time. An offset (or Z) is recommended; a value without one is taken as UTC.</param>
/// <param name="DeviceId">Optional echo of the device id; when present it must match the authenticated device.</param>
/// <param name="LeakageCurrentAmps">Residual (earth leakage) current, when the device has a differential sensor.</param>
/// <param name="RelativeHumidityPercent">Relative humidity next to the distribution board, when the device has a hygrometer.</param>
/// <param name="PanelSurfaceMoistureDetected">Water detected on the panel surface, when the device has a moisture probe.</param>
/// <param name="TemperatureCelsius">Equipment temperature in °C, when the device has a temperature probe. Optional: payloads without it keep working.</param>
public sealed record DeviceReadingResource(
    [Required, StringLength(100, MinimumLength = 1)] string ReadingId,
    [Required] DateTime? Timestamp,
    [Range(0, 100000)] float Voltage,
    [Range(0, 1000)] float Current,
    [Range(0, 1)] float PowerFactor,
    [Range(0, 1000)] float Frequency,
    [StringLength(30)] string? Source = null,
    [StringLength(36)] string? DeviceId = null,
    [Range(0, 1000)] float? LeakageCurrentAmps = null,
    [Range(0, 100)] float? RelativeHumidityPercent = null,
    bool? PanelSurfaceMoistureDetected = null,
    [Range(-50, 400)] float? TemperatureCelsius = null);

/// <summary>Readings buffered by the device during a connection loss, replayed after reconnection.</summary>
public sealed record DeviceReadingsBatchResource(
    [Required, MinLength(1), MaxLength(DeviceReadingsBatchResource.MaxReadings)] IReadOnlyList<DeviceReadingResource> Readings)
{
    public const int MaxReadings = 1000;
}

/// <param name="Status">ACCEPTED, DUPLICATE, CONFLICT or REJECTED.</param>
public sealed record ReadingOutcomeResource(string ReadingId, string Status, string? Reason);

public sealed record ReadingsBatchResultResource(int Accepted, int Duplicate, int Conflict, int Rejected,
    IReadOnlyList<ReadingOutcomeResource> Results);
