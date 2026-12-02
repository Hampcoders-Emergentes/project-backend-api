using System.Security.Cryptography;

namespace Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;

/// <summary>
///     The code (and QR) a store's manager shows so new kitchen workers can register themselves. A store has at most one
///     open invite at a time: rotating revokes the current one. An invite is usable until it expires or is revoked and can
///     be used by any number of workers (each join is still limited by the plan).
/// </summary>
public sealed class StoreWorkerInvite
{
    public const string Prefix = "EL";
    public const int MaxCodeLength = 32;
    /// <summary>No 0/O or 1/I: the code is read aloud and typed by hand when the camera cannot scan the QR.</summary>
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public string Id { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    /// <summary>Normalized (upper case) code, <c>EL-XXXX-YYYY</c>.</summary>
    public string Code { get; private set; } = null!;
    public string CreatedByUserId { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    private StoreWorkerInvite() { }

    public static StoreWorkerInvite Issue(string storeId, string createdByUserId, DateTime nowUtc, TimeSpan lifetime)
    {
        if (string.IsNullOrWhiteSpace(storeId)) throw new ArgumentException("storeId is required.");
        return new()
        {
            Id = "inv-" + Guid.NewGuid().ToString("N"), StoreId = storeId, Code = NewCode(), CreatedByUserId = createdByUserId,
            CreatedAtUtc = nowUtc, ExpiresAtUtc = nowUtc + lifetime
        };
    }

    public bool IsActive(DateTime nowUtc) => RevokedAtUtc == null && ExpiresAtUtc > nowUtc;

    public void Revoke(DateTime nowUtc) => RevokedAtUtc ??= nowUtc;

    /// <summary>The deep link encoded in the QR; the mobile app opens it and reads <c>code</c>.</summary>
    public string QrPayload => "electrolink://join?code=" + Uri.EscapeDataString(Code);

    /// <summary>Canonical form of a code typed or scanned by a user (trimmed, upper case); null when it cannot be a code.</summary>
    public static string? NormalizeCode(string? raw)
    {
        var value = (raw ?? "").Trim().ToUpperInvariant();
        return value.Length is 0 or > MaxCodeLength ? null : value;
    }

    private static string NewCode()
    {
        string Block() => string.Create(4, 0, (span, _) => { for (var i = 0; i < span.Length; i++) span[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]; });
        return $"{Prefix}-{Block()}-{Block()}";
    }
}
