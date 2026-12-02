using System.Security.Cryptography;
using System.Text;
using Hampcoders.Electrolink.API.IoTDevices.Application;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.IoTDevices.Infrastructure.Security;

/// <summary>
///     AES-256-GCM with the master key from <c>IoT:KeyEncryptionKey</c> (base64, 32 bytes, supplied through the
///     environment and never committed). Stored form: <c>v1.base64(nonce | tag | ciphertext)</c> with the device id as
///     associated data.
/// </summary>
public sealed class AesGcmDeviceKeyVault : IDeviceKeyVault
{
    private const string Version = "v1.";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[]? masterKey;

    public AesGcmDeviceKeyVault(IOptions<IoTDeviceSettings> settings, ILogger<AesGcmDeviceKeyVault> logger)
    {
        var configured = settings.Value.KeyEncryptionKey;
        if (string.IsNullOrWhiteSpace(configured))
        {
            logger.LogWarning("[IoT] IoT:KeyEncryptionKey is not set: device keys cannot be recovered after they are first shown.");
            return;
        }
        try { masterKey = Convert.FromBase64String(configured.Trim()); }
        catch (FormatException) { masterKey = null; }
        if (masterKey is { Length: 32 }) return;
        masterKey = null;
        logger.LogError("[IoT] IoT:KeyEncryptionKey must be 32 random bytes encoded as base64: device key recovery is disabled.");
    }

    public bool IsAvailable => masterKey != null;

    public string Protect(string deviceId, string secret)
    {
        if (masterKey == null) throw new InvalidOperationException("Device key encryption is not configured.");
        var plain = Encoding.UTF8.GetBytes(secret);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(masterKey, TagSize);
        aes.Encrypt(nonce, plain, cipher, tag, Encoding.UTF8.GetBytes(deviceId));
        return Version + Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    public string? Unprotect(string deviceId, string protectedSecret)
    {
        if (masterKey == null || !protectedSecret.StartsWith(Version, StringComparison.Ordinal)) return null;
        try
        {
            var data = Convert.FromBase64String(protectedSecret[Version.Length..]);
            if (data.Length <= NonceSize + TagSize) return null;
            var plain = new byte[data.Length - NonceSize - TagSize];
            using var aes = new AesGcm(masterKey, TagSize);
            aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), plain,
                Encoding.UTF8.GetBytes(deviceId));
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception e) when (e is FormatException or CryptographicException) { return null; }
    }
}
