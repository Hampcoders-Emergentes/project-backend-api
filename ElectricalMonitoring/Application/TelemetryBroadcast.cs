namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Application;

/// <summary>A live reading pushed to the store's clients ("ReceiveTelemetry"): the equipment and its latest reading.</summary>
public sealed record LiveTelemetryResource(string EquipmentId, EquipmentMeasurementResource Reading);

/// <summary>
///     Tells the clients watching a store about a freshly stored live reading. Best effort: a failure to publish
///     must never fail the ingestion of the reading, and events are not replayed.
/// </summary>
public interface ITelemetryBroadcastPort
{
    Task PublishAsync(string storeId, LiveTelemetryResource telemetry, CancellationToken ct);
}
