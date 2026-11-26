using Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Repositories;
using Hampcoders.Electrolink.API.IoTDevices.Interfaces.Events;
using MediatR;

namespace Hampcoders.Electrolink.API.IoTDevices.Application;

/// <summary>
///     Verifies X-Device-Key credentials for the IAM pipeline. A successful authentication is also the device's
///     heartbeat: any request it manages to authenticate proves it is alive.
/// </summary>
public sealed class DeviceCredentialAuthenticator(IDeviceRepository devices, IPublisher publisher,
    ILogger<DeviceCredentialAuthenticator> logger) : IDeviceCredentialAuthenticator
{
    public async Task<AuthenticatedDevice?> AuthenticateAsync(string presentedKey, CancellationToken ct)
    {
        if (!DeviceKey.TryParse(presentedKey, out var deviceId, out var secret)) return null;
        var device = await devices.FindAsync(deviceId, ct);
        if (device is not { IsActive: true } || !DeviceKey.Matches(secret, device.KeyHash)) return null;

        var now = DateTime.UtcNow;
        if (device.NeedsHeartbeatWrite(now))
        {
            var cameOnline = device.RecordHeartbeat(now);
            await devices.Save(ct);
            if (cameOnline)
            {
                logger.LogInformation("[IoT] Device {DeviceId} of store {StoreId} is online", device.Id, device.StoreId);
                await publisher.Publish(new DeviceCameOnline(device.Id, device.StoreId, now), ct);
            }
        }
        return new AuthenticatedDevice(device.Id, device.StoreId);
    }
}
