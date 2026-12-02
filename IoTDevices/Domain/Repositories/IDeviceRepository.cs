using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.IoTDevices.Domain.Repositories;

public interface IDeviceRepository
{
    /// <summary>Tracked: changes are written by <see cref="Save"/>.</summary>
    Task<Device?> FindAsync(string deviceId, CancellationToken ct);
    Task<Device?> FindOwnedAsync(UserId owner, string storeId, string deviceId, CancellationToken ct);
    Task<IReadOnlyList<Device>> ListByStoreAsync(UserId owner, string storeId, CancellationToken ct);
    /// <summary>Tracked: online devices whose last heartbeat is older than the cutoff.</summary>
    Task<IReadOnlyList<Device>> SilentOnlineAsync(DateTime lastSeenBeforeUtc, int take, CancellationToken ct);
    void Add(Device device);
    Task Save(CancellationToken ct);
}

public sealed class DeviceConflictException() : Exception("A device with this serial number is already registered.");
public sealed class DeviceNotFoundException() : Exception("Device not found.");

/// <summary>The device key cannot be shown again: issued before recovery existed, or key encryption is not configured.</summary>
public sealed class DeviceKeyNotRecoverableException()
    : InvalidOperationException("This device key cannot be recovered. Rotate the key to issue a new one.");
