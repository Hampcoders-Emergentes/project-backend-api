using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;

namespace Hampcoders.Electrolink.API.IAM.Domain.Repositories;

/// <param name="OperatorId">User who performed the action.</param>
/// <param name="Resource">Case-insensitive fragment of the endpoint template (e.g. "alerts" or "assign").</param>
/// <param name="Category">Only this category (an explicit HTTP_READ shows reads even without <paramref name="IncludeReads"/>).</param>
/// <param name="IncludeReads">False hides HTTP_READ entries when no category is given.</param>
public sealed record AuditLogFilter(string StoreId, DateTime? FromUtc, DateTime? ToUtc, string? Action, string? Status,
    string? OperatorId = null, string? Resource = null, string? Category = null, bool IncludeReads = false, string? EventType = null);

public interface IAuditLogRepository
{
    Task AppendAsync(IReadOnlyCollection<AuditLogEntry> entries, CancellationToken ct);
    /// <summary>Newest first, with the number of entries matching the filter.</summary>
    Task<(List<AuditLogEntry> Rows, int Total)> ListAsync(AuditLogFilter filter, int skip, int take, CancellationToken ct);
}
