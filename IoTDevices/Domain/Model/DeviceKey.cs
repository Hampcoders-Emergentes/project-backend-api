using System.Security.Cryptography;
using System.Text;

namespace Hampcoders.Electrolink.API.IoTDevices.Domain.Model;

/// <summary>
///     Per-device credential sent by the ESP32 in the <c>X-Device-Key</c> header as <c>&lt;deviceId&gt;.&lt;secret&gt;</c>.
///     The secret is 32 random bytes (base64url); only its SHA-256 hash is stored. A high-entropy random secret does not
///     need a slow password hash, which would cost CPU on every 1 Hz telemetry request.
/// </summary>
public static class DeviceKey
{
    private const int SecretBytes = 32;
    private const int MaxSecretLength = 128;

    /// <summary>Creates a new key for the device; returns the plain key (shown once) and its stored hash.</summary>
    public static (string PlainKey, string Hash) Issue(string deviceId)
    {
        var secret = Base64Url(RandomNumberGenerator.GetBytes(SecretBytes));
        return ($"{deviceId}.{secret}", Hash(secret));
    }

    /// <summary>Splits a presented key at its first dot. False when the shape cannot be a device key.</summary>
    public static bool TryParse(string? presented, out string deviceId, out string secret)
    {
        deviceId = secret = string.Empty;
        if (string.IsNullOrWhiteSpace(presented)) return false;
        var dot = presented.IndexOf('.');
        if (dot <= 0 || dot == presented.Length - 1) return false;
        var id = presented[..dot];
        var value = presented[(dot + 1)..];
        if (!Device.IsWellFormedId(id) || value.Length > MaxSecretLength) return false;
        deviceId = id;
        secret = value;
        return true;
    }

    public static string Hash(string secret) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

    /// <summary>Constant-time comparison of the presented secret against the stored hash.</summary>
    public static bool Matches(string secret, string storedHash)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(storedHash)) return false;
        byte[] expected;
        try { expected = Convert.FromHexString(storedHash); }
        catch (FormatException) { return false; }
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(secret)), expected);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
