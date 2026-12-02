using System.Text.RegularExpressions;

namespace Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;

/// <summary>
///     Quick-login credential of a kitchen worker: national id (DNI) and a 4 to 6 digit PIN, bound to one store and
///     provisioned by that store's manager. Repeated wrong PINs lock the credential for <see cref="LockoutDuration"/>.
/// </summary>
public sealed partial class WorkerCredential
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public string Dni { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    public string FullName { get; private set; } = null!;
    public string PinHash { get; private set; } = null!;
    public int FailedPinAttempts { get; private set; }
    public DateTime? LockedUntilUtc { get; private set; }
    public string ProvisionedByUserId { get; private set; } = null!;
    /// <summary>Free-text job label the worker gave when joining through a QR invite (e.g. "Cook"); null when not given.</summary>
    public string? RoleLabel { get; private set; }
    public DateTime ProvisionedAtUtc { get; private set; }
    private WorkerCredential() { }

    internal static WorkerCredential Issue(string dni, string storeId, string fullName, string pinHash, string provisionedBy, DateTime nowUtc,
        string? roleLabel = null) => new()
    {
        Dni = NormalizeDni(dni), StoreId = storeId, FullName = NormalizeName(fullName), PinHash = pinHash,
        ProvisionedByUserId = provisionedBy, ProvisionedAtUtc = nowUtc, RoleLabel = roleLabel
    };

    public bool IsLocked(DateTime nowUtc) => LockedUntilUtc != null && LockedUntilUtc > nowUtc;

    internal void RecordFailure(DateTime nowUtc)
    {
        FailedPinAttempts++;
        if (FailedPinAttempts < MaxFailedAttempts) return;
        LockedUntilUtc = nowUtc + LockoutDuration;
        FailedPinAttempts = 0;
    }

    internal void RecordSuccess() { FailedPinAttempts = 0; LockedUntilUtc = null; }

    internal void ClearLockout() => RecordSuccess();

    internal void ReplacePin(string pinHash) { PinHash = pinHash; RecordSuccess(); }

    internal void Rename(string fullName) => FullName = NormalizeName(fullName);

    /// <summary>Peruvian DNI: exactly 8 digits.</summary>
    public static string NormalizeDni(string? dni)
    {
        var value = (dni ?? "").Trim();
        if (!DniFormat().IsMatch(value)) throw new ArgumentException("dni must contain exactly 8 digits.");
        return value;
    }

    public static string NormalizeName(string? fullName)
    {
        var value = (fullName ?? "").Trim();
        if (value.Length is < 2 or > 120) throw new ArgumentException("fullName must contain between 2 and 120 characters.");
        return value;
    }

    public const int MinPinLength = 4;
    public const int MaxPinLength = 6;

    /// <summary>4 to 6 digits; PINs made of one repeated digit (1111) or a consecutive run (1234, 654321) are rejected.</summary>
    public static void ValidatePin(string? pin)
    {
        if (pin == null || !PinFormat().IsMatch(pin)) throw new ArgumentException("pin must contain between 4 and 6 digits.");
        var d = pin.Select(c => c - '0').ToArray();
        var allSame = d.All(x => x == d[0]);
        var ascending = Enumerable.Range(1, d.Length - 1).All(i => d[i] == d[i - 1] + 1);
        var descending = Enumerable.Range(1, d.Length - 1).All(i => d[i] == d[i - 1] - 1);
        if (allSame || ascending || descending) throw new ArgumentException("pin is too easy to guess (repeated or consecutive digits).");
    }

    [GeneratedRegex(@"^\d{8}$")]
    private static partial Regex DniFormat();

    [GeneratedRegex(@"^[0-9]{4,6}$")]
    private static partial Regex PinFormat();
}
