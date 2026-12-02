using System.Collections.Concurrent;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Realtime;

/// <summary>
///     Pushes live readings to the store's realtime clients through the Notifications ACL. Devices report at up to 1 Hz,
///     so at most one event per equipment per <see cref="MinIntervalMs"/> is sent; a reading with an anomaly always goes out.
///     Never throws: a broken push channel must not reject the device's reading.
/// </summary>
public sealed class RealtimeTelemetryAdapter(IStoreRealtimeChannel realtime, ILogger<RealtimeTelemetryAdapter> logger) : ITelemetryBroadcastPort
{
    public const string EventName = "ReceiveTelemetry";
    public const long MinIntervalMs = 1_000;

    // Shared by every scoped instance: one entry per equipment, bounded by the number of monitored equipment.
    private static readonly ConcurrentDictionary<string, long> LastSentAtMs = new(StringComparer.Ordinal);

    public async Task PublishAsync(string storeId, LiveTelemetryResource telemetry, CancellationToken ct)
    {
        if (telemetry.Reading.DetectedAnomalyType == null && !TryClaim(telemetry.EquipmentId, Environment.TickCount64)) return;
        try { await realtime.PublishAsync(storeId, EventName, telemetry, ct); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning(e, "[Telemetry] Could not push a live reading of equipment {EquipmentId} to store {StoreId}",
                telemetry.EquipmentId, storeId);
        }
    }

    /// <summary>True when the equipment has not been announced within the minimum interval (and records the attempt).</summary>
    internal static bool TryClaim(string equipmentId, long nowMs)
    {
        var last = LastSentAtMs.GetOrAdd(equipmentId, long.MinValue / 2);
        if (nowMs - last < MinIntervalMs) return false;
        LastSentAtMs[equipmentId] = nowMs;
        return true;
    }
}
