using System.Security.Cryptography;

namespace Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;

/// <summary>
///     Handwritten signature of the store manager (PNG), embedded in official compliance documents. A store keeps its
///     signature history; the most recent one is used.
/// </summary>
public sealed class ComplianceSignature
{
    public const int MaxImageBytes = 256 * 1024;

    public string Id { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    public string SignerName { get; private set; } = null!;
    public string SignerTitle { get; private set; } = null!;
    public byte[] ImagePng { get; private set; } = [];
    public string Sha256 { get; private set; } = null!;
    public int WidthPx { get; private set; }
    public int HeightPx { get; private set; }
    public DateTime SignedAtUtc { get; private set; }
    public string SignedByUserId { get; private set; } = null!;
    private ComplianceSignature() { }

    /// <param name="widthPx">Dimensions of the decoded image (the caller decodes it to prove it is a usable PNG).</param>
    public static ComplianceSignature Register(string storeId, string signerName, string signerTitle, byte[] imagePng, int widthPx, int heightPx,
        string actor, DateTime nowUtc)
    {
        if (imagePng == null || imagePng.Length == 0 || imagePng.Length > MaxImageBytes)
            throw new ArgumentException($"The signature image must be a PNG of at most {MaxImageBytes / 1024} KB.");
        if (widthPx is < 50 or > 2000 || heightPx is < 20 or > 1000)
            throw new ArgumentException("The signature image must be between 50x20 and 2000x1000 pixels.");
        return new()
        {
            Id = "signature-" + Guid.NewGuid().ToString("N"), StoreId = storeId, SignerName = Text(signerName, 120, "signerName"),
            SignerTitle = Text(signerTitle, 120, "signerTitle"), ImagePng = imagePng,
            Sha256 = Convert.ToHexString(SHA256.HashData(imagePng)).ToLowerInvariant(), WidthPx = widthPx, HeightPx = heightPx,
            SignedAtUtc = nowUtc, SignedByUserId = actor
        };
    }

    private static string Text(string value, int max, string field)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0 || text.Length > max) throw new ArgumentException($"{field} is required and must contain at most {max} characters.");
        return text;
    }
}
