namespace Hampcoders.Electrolink.API.Analytics.Domain.Model.Compliance;

/// <summary>Generated occupational health and safety dossier (PDF). Kept as an official record; it does not expire.</summary>
public sealed class OhsReport
{
    public string Id { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    public string RequestedByUserId { get; private set; } = null!;
    public string FileName { get; private set; } = null!;
    public string ContentType { get; private set; } = null!;
    public byte[] Content { get; private set; } = [];
    public long SizeBytes { get; private set; }
    public DateTime FromUtc { get; private set; }
    public DateTime ToUtc { get; private set; }
    public DateTime GeneratedAtUtc { get; private set; }
    public double ComplianceScore { get; private set; }
    public string? SignatureId { get; private set; }
    private OhsReport() { }

    public static OhsReport Create(string storeId, string requestedBy, string fileName, string contentType, byte[] content, DateTime fromUtc,
        DateTime toUtc, double score, string? signatureId, DateTime nowUtc)
    {
        if (content.Length == 0) throw new ArgumentException("Report content is empty.");
        return new()
        {
            Id = "ohsreport-" + Guid.NewGuid().ToString("N"), StoreId = storeId, RequestedByUserId = requestedBy, FileName = fileName,
            ContentType = contentType, Content = content, SizeBytes = content.LongLength, FromUtc = fromUtc, ToUtc = toUtc,
            GeneratedAtUtc = nowUtc, ComplianceScore = score, SignatureId = signatureId
        };
    }

    /// <summary>Rebuilds report metadata read without its file content (listings).</summary>
    public static OhsReport Restore(string id, string storeId, string requestedBy, string fileName, string contentType, long sizeBytes,
        DateTime fromUtc, DateTime toUtc, DateTime generatedAtUtc, double score, string? signatureId) => new()
    {
        Id = id, StoreId = storeId, RequestedByUserId = requestedBy, FileName = fileName, ContentType = contentType, SizeBytes = sizeBytes,
        FromUtc = fromUtc, ToUtc = toUtc, GeneratedAtUtc = generatedAtUtc, ComplianceScore = score, SignatureId = signatureId
    };
}
