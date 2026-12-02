using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.IoTDevices.Application;

public sealed record DeviceResource(string Id, string StoreId, string SerialNumber, string? FirmwareVersion, string Status,
    string ConnectionState, DateTime? LastSeenAtUtc, DateTime RegisteredAtUtc, DateTime KeyIssuedAtUtc);

/// <param name="DeviceKey">Plain credential for the firmware's X-Device-Key header. Returned only once.</param>
public sealed record DeviceCredentialResource(DeviceResource Device, string DeviceKey);

/// <summary>Store manager operations on the store's device registry.</summary>
public sealed class DeviceRegistryService(IDeviceRepository devices, IStoreAccessFacade stores,
    Subscriptions.Interfaces.ACL.ISubscriptionPlanFacade? plans = null, IDeviceKeyVault? vault = null)
{
    public async Task<DeviceCredentialResource> Register(UserId actor, string storeId, string serialNumber, string? firmwareVersion,
        CancellationToken ct)
    {
        await RequireStore(actor, storeId, ct);
        if (plans != null)
        {
            var limits = await plans.LimitsFor(actor, ct);
            Subscriptions.Interfaces.ACL.PlanLimitGuard.EnsureRoom(limits, limits.MaxSensorsPerStore,
                (await devices.ListByStoreAsync(actor, storeId, ct)).Count(d => d.IsActive), "sensors per store");
        }
        var (device, key) = Device.Register(actor, storeId, serialNumber, firmwareVersion, DateTime.UtcNow);
        KeepRecoverable(device, key);
        devices.Add(device);
        await devices.Save(ct);
        return new(Resource(device), key);
    }

    public async Task<IReadOnlyList<DeviceResource>> List(UserId actor, string storeId, CancellationToken ct)
    {
        await RequireStore(actor, storeId, ct);
        return (await devices.ListByStoreAsync(actor, storeId, ct)).Select(Resource).ToList();
    }

    public async Task<DeviceResource> Get(UserId actor, string storeId, string deviceId, CancellationToken ct) =>
        Resource(await RequireDevice(actor, storeId, deviceId, ct));

    public async Task<DeviceCredentialResource> RotateKey(UserId actor, string storeId, string deviceId, CancellationToken ct)
    {
        var device = await RequireDevice(actor, storeId, deviceId, ct);
        var key = device.RotateKey(DateTime.UtcNow);
        KeepRecoverable(device, key);
        await devices.Save(ct);
        return new(Resource(device), key);
    }

    /// <summary>
    ///     Shows the current key again to the store manager. The secret is decrypted only for this call; a ciphertext that
    ///     no longer matches the stored hash is treated as unrecoverable instead of returning a key that would not work.
    /// </summary>
    public async Task<DeviceCredentialResource> RevealKey(UserId actor, string storeId, string deviceId, CancellationToken ct)
    {
        var device = await RequireDevice(actor, storeId, deviceId, ct);
        if (!device.IsActive) throw new InvalidOperationException("The device is decommissioned.");
        var secret = device.KeySecretProtected is { } sealedSecret ? vault?.Unprotect(device.Id, sealedSecret) : null;
        if (secret == null || !DeviceKey.Matches(secret, device.KeyHash)) throw new DeviceKeyNotRecoverableException();
        return new(Resource(device), $"{device.Id}.{secret}");
    }

    private void KeepRecoverable(Device device, string plainKey)
    {
        if (vault is not { IsAvailable: true } || !DeviceKey.TryParse(plainKey, out _, out var secret)) return;
        device.KeepRecoverable(vault.Protect(device.Id, secret));
    }

    public async Task<DeviceResource> Decommission(UserId actor, string storeId, string deviceId, CancellationToken ct)
    {
        var device = await RequireDevice(actor, storeId, deviceId, ct);
        device.Decommission(DateTime.UtcNow);
        await devices.Save(ct);
        return Resource(device);
    }

    private async Task RequireStore(UserId actor, string storeId, CancellationToken ct)
    {
        if (!await stores.CanManage(actor, storeId, ct)) throw new DeviceNotFoundException();
    }

    private async Task<Device> RequireDevice(UserId actor, string storeId, string deviceId, CancellationToken ct)
    {
        await RequireStore(actor, storeId, ct);
        if (!Device.IsWellFormedId(deviceId)) throw new DeviceNotFoundException();
        return await devices.FindOwnedAsync(actor, storeId, deviceId, ct) ?? throw new DeviceNotFoundException();
    }

    public static DeviceResource Resource(Device d) => new(d.Id, d.StoreId, d.SerialNumber, d.FirmwareVersion, d.Status,
        d.ConnectionState, d.LastSeenAtUtc, d.RegisteredAtUtc, d.KeyIssuedAtUtc);
}
