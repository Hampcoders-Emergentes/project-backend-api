using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Repositories;
using Hampcoders.Electrolink.API.IoTDevices.Interfaces.Events;
using MediatR;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.IoTDevices.Application;

/// <summary>Bound from "IoT".</summary>
public sealed class IoTDeviceSettings
{
    /// <summary>An online device with no heartbeat for longer than this is marked OFFLINE (30 s).</summary>
    public int OfflineAfterSeconds { get; set; } = 30;
    public int SweepIntervalSeconds { get; set; } = 10;
    /// <summary>Base64 of 32 random bytes that encrypt device key secrets at rest. Environment variable IoT__KeyEncryptionKey.</summary>
    public string? KeyEncryptionKey { get; set; }
}

/// <summary>Marks silent devices offline and announces each transition after it is committed.</summary>
public sealed class DeviceConnectivitySweep(IDeviceRepository devices, IPublisher publisher, IOptions<IoTDeviceSettings> settings,
    ILogger<DeviceConnectivitySweep> logger)
{
    private const int BatchSize = 200;

    public async Task<int> Run(DateTime nowUtc, CancellationToken ct)
    {
        var window = TimeSpan.FromSeconds(Math.Max(1, settings.Value.OfflineAfterSeconds));
        var silent = await devices.SilentOnlineAsync(nowUtc - window, BatchSize, ct);
        var offline = silent.Where(d => d.MarkOfflineIfSilent(nowUtc, window)).ToList();
        if (offline.Count == 0) return 0;
        await devices.Save(ct);
        foreach (var device in offline)
        {
            logger.LogWarning("[IoT] Device {DeviceId} of store {StoreId} went offline (last seen {LastSeen:o})",
                device.Id, device.StoreId, device.LastSeenAtUtc);
            await publisher.Publish(new DeviceWentOffline(device.Id, device.StoreId, device.LastSeenAtUtc!.Value, nowUtc), ct);
        }
        return offline.Count;
    }
}
