namespace Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;

/// <summary>What a profile photo may be: JPEG, PNG or WebP, at most 5 MB.</summary>
public static class ProfilePhotoPolicy
{
    public const long MaxBytes = 5L * 1024 * 1024;
    public static readonly IReadOnlyList<string> AllowedFormats = ["jpg", "jpeg", "png", "webp"];

    public static bool IsAllowedFormat(string? format) =>
        format != null && AllowedFormats.Contains(format.Trim().TrimStart('.').ToLowerInvariant());

    /// <summary>Recognises the image format from the first bytes of the file (the extension and Content-Type can lie).</summary>
    public static string? SniffFormat(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF) return "jpg";
        if (header.Length >= 8 && header[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "png";
        if (header.Length >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8)) return "webp";
        return null;
    }
}
