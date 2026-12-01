namespace Hampcoders.Electrolink.API.AlertManagement.Application;

/// <summary>Bound from "ReportPhotos".</summary>
public sealed class ReportPhotoSettings
{
    public const string SectionName = "ReportPhotos";

    /// <summary>Minimum lifetime of the photo URLs returned in alert reads (they are renewed on every read).</summary>
    public int UrlLifetimeMinutes { get; set; } = 60;
    /// <summary>How long after the alert is resolved photos are still accepted (offline queues on the phone).</summary>
    public int AttachWindowAfterResolutionHours { get; set; } = 24;
    /// <summary>Days photos are kept after their alert is resolved; 0 keeps them forever.</summary>
    public int RetentionDays { get; set; } = 365;
    /// <summary>
    ///     Incoming transformation applied by the provider when the file is stored. The default bounds the resolution and strips
    ///     all metadata (EXIF, including GPS location, IPTC and XMP) before anything is kept.
    /// </summary>
    public string IncomingTransformation { get; set; } = "c_limit,fl_force_strip,h_2560,w_2560";
    /// <summary>Runs the sweep that deletes unregistered uploads and photos past retention.</summary>
    public bool MaintenanceEnabled { get; set; } = true;
    public int MaintenanceIntervalMinutes { get; set; } = 30;
    /// <summary>Age after which an upload signature that was never registered has its file deleted (signatures last 1 hour).</summary>
    public int UnregisteredUploadGraceMinutes { get; set; } = 120;

    public TimeSpan AttachWindow => TimeSpan.FromHours(Math.Max(0, AttachWindowAfterResolutionHours));
}

/// <param name="Url">Endpoint the file is POSTed to (multipart/form-data).</param>
/// <param name="Fields">Every form field to send with the file, exactly as returned.</param>
/// <param name="ExpiresAtUtc">The provider refuses the signature after this instant.</param>
public sealed record ReportPhotoUploadTicket(string Url, IReadOnlyDictionary<string, string> Fields, string Signature, long Timestamp,
    string ApiKey, DateTime ExpiresAtUtc);

/// <summary>File as the storage provider describes it.</summary>
public sealed record StoredReportPhoto(string ProviderId, string Format, long SizeBytes, int? Width, int? Height);

/// <summary>Signed, temporary links to a stored photo.</summary>
/// <param name="ThumbnailUrl">Signed link to a small rendition (400×300).</param>
public sealed record ReportPhotoLinks(string Url, DateTime UrlExpiresAtUtc, string ThumbnailUrl);

/// <summary>The storage provider failed or could not be reached (502).</summary>
public sealed class ReportPhotoStorageException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
///     Private storage of anomaly report photos. Files are uploaded by the phone straight to the provider with a signature that
///     is bound to one provider id, the allowed formats and an incoming transformation; the API never receives the bytes.
/// </summary>
public interface IReportPhotoStorage
{
    /// <summary>False when no provider is configured: photo endpoints answer 503 and reads return no links.</summary>
    bool IsEnabled { get; }

    ReportPhotoUploadTicket SignUpload(string providerId, DateTime nowUtc);

    /// <summary>The stored file, or null when nothing was uploaded under that id.</summary>
    /// <exception cref="ReportPhotoStorageException">The provider failed.</exception>
    Task<StoredReportPhoto?> Find(string providerId, CancellationToken ct);

    /// <summary>Signed links for a read; they expire no sooner than the configured lifetime.</summary>
    ReportPhotoLinks? Links(string providerId, string format, DateTime nowUtc);

    /// <summary>Deletes the file; true when it is gone (also when it never existed).</summary>
    /// <exception cref="ReportPhotoStorageException">The provider failed.</exception>
    Task<bool> Delete(string providerId, CancellationToken ct);
}

/// <summary>Used when file storage is disabled.</summary>
public sealed class DisabledReportPhotoStorage : IReportPhotoStorage
{
    public bool IsEnabled => false;
    public ReportPhotoUploadTicket SignUpload(string providerId, DateTime nowUtc) =>
        throw new InvalidOperationException("Photo storage is not configured.");
    public Task<StoredReportPhoto?> Find(string providerId, CancellationToken ct) => Task.FromResult<StoredReportPhoto?>(null);
    public ReportPhotoLinks? Links(string providerId, string format, DateTime nowUtc) => null;
    public Task<bool> Delete(string providerId, CancellationToken ct) => Task.FromResult(true);
}
