using System.Text.RegularExpressions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.IoTDevices.Domain.Model;

public static class DeviceStatus
{
    public const string Active = "ACTIVE";
    public const string Decommissioned = "DECOMMISSIONED";
}

public static class DeviceConnectionState
{
    public const string NeverSeen = "NEVER_SEEN";
    public const string Online = "ONLINE";
    public const string Offline = "OFFLINE";
}

/// <summary>
///     An ESP32 sensor registered to a store. Owns the device credential and the connectivity state derived from its
///     heartbeats (every authenticated request from the device counts as one).
/// </summary>
public sealed partial class Device
{
    public const string IdPrefix = "dev-";
    public const int SerialMaxLength = 100;
    public const int FirmwareMaxLength = 40;
    /// <summary>Heartbeats closer together than this are not written again (limits writes at 1 Hz telemetry).</summary>
    public static readonly TimeSpan HeartbeatWriteInterval = TimeSpan.FromSeconds(5);

    public string Id { get; private set; } = null!;
    public UserId OwnerUserId { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    public string SerialNumber { get; private set; } = null!;
    public string? FirmwareVersion { get; private set; }
    public string KeyHash { get; private set; } = null!;
    /// <summary>
    ///     The key secret encrypted at rest so the owner can view the key again. Null when it was issued before recovery
    ///     existed or key encryption is not configured. Authentication only ever uses <see cref="KeyHash"/>.
    /// </summary>
    public string? KeySecretProtected { get; private set; }
    public string Status { get; private set; } = null!;
    public string ConnectionState { get; private set; } = null!;
    public DateTime? LastSeenAtUtc { get; private set; }
    public DateTime? ConnectionChangedAtUtc { get; private set; }
    public DateTime RegisteredAtUtc { get; private set; }
    public DateTime KeyIssuedAtUtc { get; private set; }
    public DateTime? DecommissionedAtUtc { get; private set; }

    private Device() { }

    public bool IsActive => Status == DeviceStatus.Active;

    public static (Device Device, string PlainKey) Register(UserId owner, string storeId, string serialNumber,
        string? firmwareVersion, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (string.IsNullOrWhiteSpace(storeId) || !storeId.StartsWith("store-", StringComparison.Ordinal) || storeId.Length > 38)
            throw new ArgumentException("Invalid store identifier.");
        var device = new Device
        {
            Id = IdPrefix + Guid.NewGuid().ToString("N"),
            OwnerUserId = owner,
            StoreId = storeId,
            SerialNumber = Serial(serialNumber),
            FirmwareVersion = Firmware(firmwareVersion),
            Status = DeviceStatus.Active,
            ConnectionState = DeviceConnectionState.NeverSeen,
            RegisteredAtUtc = nowUtc
        };
        return (device, device.IssueKey(nowUtc));
    }

    /// <summary>Replaces the credential; the previous key stops working immediately.</summary>
    public string RotateKey(DateTime nowUtc)
    {
        EnsureActive();
        return IssueKey(nowUtc);
    }

    public void Decommission(DateTime nowUtc)
    {
        if (!IsActive) return;
        Status = DeviceStatus.Decommissioned;
        KeySecretProtected = null;
        DecommissionedAtUtc = nowUtc;
        ConnectionState = DeviceConnectionState.Offline;
        ConnectionChangedAtUtc = nowUtc;
    }

    /// <summary>True when the heartbeat changes state or the stored last-seen time is old enough to refresh.</summary>
    public bool NeedsHeartbeatWrite(DateTime nowUtc) =>
        ConnectionState != DeviceConnectionState.Online || LastSeenAtUtc == null || nowUtc - LastSeenAtUtc.Value >= HeartbeatWriteInterval;

    /// <summary>Records proof of life. Returns true when the device just came online.</summary>
    public bool RecordHeartbeat(DateTime nowUtc)
    {
        EnsureActive();
        if (LastSeenAtUtc == null || nowUtc > LastSeenAtUtc.Value) LastSeenAtUtc = nowUtc;
        if (ConnectionState == DeviceConnectionState.Online) return false;
        ConnectionState = DeviceConnectionState.Online;
        ConnectionChangedAtUtc = nowUtc;
        return true;
    }

    /// <summary>Marks an online device offline when it has been silent for longer than the window. True on transition.</summary>
    public bool MarkOfflineIfSilent(DateTime nowUtc, TimeSpan window)
    {
        if (ConnectionState != DeviceConnectionState.Online || LastSeenAtUtc == null || nowUtc - LastSeenAtUtc.Value <= window)
            return false;
        ConnectionState = DeviceConnectionState.Offline;
        ConnectionChangedAtUtc = nowUtc;
        return true;
    }

    public static bool IsWellFormedId(string? id) =>
        id != null && id.StartsWith(IdPrefix, StringComparison.Ordinal) && Guid.TryParseExact(id[IdPrefix.Length..], "N", out _);

    private string IssueKey(DateTime nowUtc)
    {
        var (plain, hash) = DeviceKey.Issue(Id);
        KeyHash = hash;
        KeySecretProtected = null; // a stale ciphertext must never outlive the key it belongs to
        KeyIssuedAtUtc = nowUtc;
        return plain;
    }

    /// <summary>Stores the encrypted secret of the key just issued so it can be shown again.</summary>
    public void KeepRecoverable(string protectedSecret)
    {
        if (string.IsNullOrWhiteSpace(protectedSecret)) throw new ArgumentException("The protected secret is required.");
        EnsureActive();
        KeySecretProtected = protectedSecret;
    }

    private void EnsureActive()
    {
        if (!IsActive) throw new InvalidOperationException("The device is decommissioned.");
    }

    private static string Serial(string value)
    {
        var serial = value?.Trim() ?? string.Empty;
        if (serial.Length is 0 or > SerialMaxLength || !SerialPattern().IsMatch(serial))
            throw new ArgumentException($"Serial number is required: 1-{SerialMaxLength} characters among letters, digits and . _ : -");
        return serial;
    }

    private static string? Firmware(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var firmware = value.Trim();
        if (firmware.Length > FirmwareMaxLength) throw new ArgumentException($"Firmware version must contain at most {FirmwareMaxLength} characters.");
        return firmware;
    }

    [GeneratedRegex("^[A-Za-z0-9._:-]+$", RegexOptions.None, matchTimeoutMilliseconds: 100)]
    private static partial Regex SerialPattern();
}
