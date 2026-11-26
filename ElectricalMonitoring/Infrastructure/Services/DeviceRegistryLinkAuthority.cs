using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.IoTDevices.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Services;

/// <summary>Equipment links accept only active devices registered by the same owner in the IoT device registry.</summary>
public sealed class DeviceRegistryLinkAuthority(IIoTDeviceFacade devices) : IDeviceLinkAuthority
{
    public async Task<AuthorizedDevice?> Verify(UserId owner, string deviceId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return null;
        var device = await devices.FindAsync(deviceId, ct);
        if (device is not { IsActive: true } || device.OwnerUserId != owner.Value) return null;
        return new(device.DeviceId, device.SerialNumber, device.StoreId);
    }
}
