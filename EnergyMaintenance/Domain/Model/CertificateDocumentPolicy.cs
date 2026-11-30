namespace Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;

/// <summary>
///     Files accepted as the scanned or digital copy of a maintenance certificate: PDF, JPEG, PNG or WebP, at most
///     <see cref="MaxBytes"/>. The format is checked by content (file signature), declared MIME type and extension, so a
///     renamed file is rejected.
/// </summary>
public static class CertificateDocumentPolicy
{
    public const long MaxBytes = 10 * 1024 * 1024;
    public const int HeaderBytes = 12;

    private static readonly Dictionary<string, (string[] Extensions, string[] ContentTypes)> Formats = new()
    {
        ["pdf"] = ([".pdf"], ["application/pdf"]),
        ["jpg"] = ([".jpg", ".jpeg"], ["image/jpeg", "image/jpg"]),
        ["png"] = ([".png"], ["image/png"]),
        ["webp"] = ([".webp"], ["image/webp"]),
    };

    public static IReadOnlyList<string> AllowedContentTypes => ["application/pdf", "image/jpeg", "image/png", "image/webp"];

    /// <summary>Format detected from the first bytes of the file, or null.</summary>
    public static string? SniffFormat(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 5 && header[..5].SequenceEqual("%PDF-"u8)) return "pdf";
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF) return "jpg";
        if (header.Length >= 8 && header[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "png";
        if (header.Length >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8)) return "webp";
        return null;
    }

    /// <summary>The format when content, declared MIME type and extension agree; otherwise null.</summary>
    public static string? Accept(ReadOnlySpan<byte> header, string? contentType, string? fileName)
    {
        var format = SniffFormat(header);
        if (format == null) return null;
        var (extensions, contentTypes) = Formats[format];
        var extension = Path.GetExtension(fileName ?? "").ToLowerInvariant();
        var mime = (contentType ?? "").Split(';')[0].Trim().ToLowerInvariant();
        return extensions.Contains(extension) && contentTypes.Contains(mime) ? format : null;
    }
}
