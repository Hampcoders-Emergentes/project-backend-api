using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Application;

/// <summary>A registered, active device owned by the actor.</summary>
public sealed record AuthorizedDevice(string DeviceId, string SerialNumber, string StoreId);
public interface IDeviceLinkAuthority
{
    /// <summary>Null when the device is unknown, decommissioned or owned by someone else.</summary>
    Task<AuthorizedDevice?> Verify(UserId owner, string deviceId, CancellationToken ct);
}
public sealed class EquipmentAccessException() : Exception("Device access denied.");
public sealed class EquipmentConflictException() : Exception("Conflicting device link or reading identity.");
public sealed class DeviceNotLinkedException() : Exception("The device is not linked to any equipment.");
