namespace Hampcoders.Electrolink.API.IoTDevices.Application;

/// <summary>
///     Reversible encryption of device key secrets at rest. The ciphertext is bound to the device id, so it cannot be
///     moved to another device row.
/// </summary>
public interface IDeviceKeyVault
{
    /// <summary>False when no encryption key is configured; keys are then not recoverable.</summary>
    bool IsAvailable { get; }

    string Protect(string deviceId, string secret);

    /// <summary>Null when the value was tampered with, belongs to another device or was sealed with another key.</summary>
    string? Unprotect(string deviceId, string protectedSecret);
}
