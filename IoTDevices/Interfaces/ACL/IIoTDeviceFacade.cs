using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Repositories;

namespace Hampcoders.Electrolink.API.IoTDevices.Interfaces.ACL;

public sealed record DeviceSnapshot(string DeviceId, string OwnerUserId, string StoreId, string SerialNumber, bool IsActive,
    string ConnectionState, DateTime? LastSeenAtUtc);

/// <summary>Public ACL of IoT Device Management for other contexts.</summary>
public interface IIoTDeviceFacade
{
    Task<DeviceSnapshot?> FindAsync(string deviceId, CancellationToken ct);
}

public sealed class IoTDeviceFacade(IDeviceRepository devices) : IIoTDeviceFacade
{
    public async Task<DeviceSnapshot?> FindAsync(string deviceId, CancellationToken ct)
    {
        var d = await devices.FindAsync(deviceId, ct);
        return d == null ? null : new(d.Id, d.OwnerUserId.Value, d.StoreId, d.SerialNumber, d.IsActive, d.ConnectionState, d.LastSeenAtUtc);
    }
}
