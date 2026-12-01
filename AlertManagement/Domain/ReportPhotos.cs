using System.Security.Cryptography;
using System.Text;

namespace Hampcoders.Electrolink.API.AlertManagement.Domain;

/// <summary>Limits of the photos a worker attaches to an anomaly report.</summary>
public static class ReportPhotoRules
{
    public const int MaxPhotosPerReport = 3;
    public const long MaxBytes = 5L * 1024 * 1024;
    /// <summary>Formats accepted by the upload signature and checked again when the photo is registered.</summary>
    public static readonly IReadOnlyList<string> AllowedFormats = ["jpg", "jpeg", "png", "webp"];
    /// <summary>Signatures handed out per report within <see cref="SignatureWindow"/> before further requests are throttled.</summary>
    public const int MaxSignaturesPerWindow = 10;
    public static readonly TimeSpan SignatureWindow = TimeSpan.FromHours(1);

    /// <summary>Storage folder of a report's photos. The server decides it; the upload signature is bound to it.</summary>
    public static string Folder(string storeId, string reportId) => $"electrolink/stores/{storeId}/reports/{reportId}";

    public static bool IsAllowedFormat(string? format) =>
        format != null && AllowedFormats.Contains(format.Trim().ToLowerInvariant());
}

/// <summary>
///     One submission of an anomaly report: the one that opened a manual incident or a later one attached to it. Identifies the
///     report across retries (client request key) and is the owner of its photos.
/// </summary>
public sealed class ManualReportRecord
{
    public string Id { get; private set; } = null!;
    public string AlertId { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    /// <summary>User that submitted the report (worker account or manager); only that worker may attach photos.</summary>
    public string SubmittedByUserId { get; private set; } = null!;
    /// <summary>Idempotency-Key sent with the report, or null.</summary>
    public string? ClientRequestKey { get; private set; }
    /// <summary>Hash of the reported content, to refuse a reused key with different content.</summary>
    public string ContentFingerprint { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }
    private ManualReportRecord() { }

    public static string NewId() => "rep-" + Guid.NewGuid().ToString("N");

    public static ManualReportRecord Record(string reportId, string alertId, string storeId, string submittedByUserId, string? clientRequestKey,
        string contentFingerprint, DateTime nowUtc)
    {
        if (clientRequestKey != null && (clientRequestKey.Length == 0 || clientRequestKey.Length > 128))
            throw new ArgumentException("Idempotency-Key must contain between 1 and 128 characters.");
        return new()
        {
            Id = reportId, AlertId = alertId, StoreId = storeId, SubmittedByUserId = submittedByUserId, ClientRequestKey = clientRequestKey,
            ContentFingerprint = contentFingerprint, CreatedAtUtc = nowUtc
        };
    }

    /// <summary>Stable hash of what was reported (area, equipment, category and description).</summary>
    public static string Fingerprint(string areaId, string equipmentId, string category, string description) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', (areaId ?? "").Trim(), (equipmentId ?? "").Trim(),
            (category ?? "").Trim().ToUpperInvariant(), (description ?? "").Trim())))).ToLowerInvariant();
}

/// <summary>A photo stored by the storage provider and registered against one report of a manual incident.</summary>
public sealed class ReportPhoto
{
    public string Id { get; private set; } = null!;
    public string AlertId { get; private set; } = null!;
    public string ReportId { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    /// <summary>Provider identifier of the file (Cloudinary public id), inside the report's folder.</summary>
    public string ProviderId { get; private set; } = null!;
    /// <summary>Format, size and dimensions as reported by the storage provider (never by the client).</summary>
    public string Format { get; private set; } = null!;
    public long SizeBytes { get; private set; }
    public int? Width { get; private set; }
    public int? Height { get; private set; }
    public string UploadedByUserId { get; private set; } = null!;
    public DateTime UploadedAtUtc { get; private set; }
    private ReportPhoto() { }

    public static ReportPhoto Register(ManualReportRecord report, string providerId, string format, long sizeBytes, int? width, int? height,
        string uploadedByUserId, DateTime nowUtc) => new()
    {
        Id = "rph-" + Guid.NewGuid().ToString("N"), AlertId = report.AlertId, ReportId = report.Id, StoreId = report.StoreId,
        ProviderId = providerId, Format = format.Trim().ToLowerInvariant(), SizeBytes = sizeBytes, Width = width, Height = height,
        UploadedByUserId = uploadedByUserId, UploadedAtUtc = nowUtc
    };
}

/// <summary>
///     Upload signature handed out for one future photo of a report. Registration only accepts files whose provider id was
///     issued for that report; issued files never registered are deleted by the maintenance sweep.
/// </summary>
public sealed class ReportPhotoUpload
{
    public string ProviderId { get; private set; } = null!;
    public string ReportId { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    public string IssuedToUserId { get; private set; } = null!;
    public DateTime IssuedAtUtc { get; private set; }
    public DateTime? RegisteredAtUtc { get; private set; }
    private ReportPhotoUpload() { }

    public static ReportPhotoUpload Issue(ManualReportRecord report, string issuedToUserId, DateTime nowUtc) => new()
    {
        ProviderId = ReportPhotoRules.Folder(report.StoreId, report.Id) + "/" + "ph-" + Guid.NewGuid().ToString("N"),
        ReportId = report.Id, StoreId = report.StoreId, IssuedToUserId = issuedToUserId, IssuedAtUtc = nowUtc
    };

    public void MarkRegistered(DateTime nowUtc) => RegisteredAtUtc ??= nowUtc;
}
