using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Hampcoders.Electrolink.API.Shared.Application.Auditing;
using System.Text.Json;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Application.Time;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.IAM.Application.Internal.QueryServices;

public sealed record GetStoreAuditLogsQuery(UserId Actor, string StoreId, string? From, string? To, string? Action, string? Status,
    int Page, int PageSize, string? OperatorId = null, string? Resource = null, string? Category = null, bool IncludeReads = false,
    string? EventType = null);

/// <summary>One audit record of a store.</summary>
/// <param name="EventType">Business event, e.g. ALERT_ACKNOWLEDGED, THRESHOLD_UPDATED, ACCESS_DENIED.</param>
/// <param name="Category">SECURITY, ALERTS, CONFIGURATION, COMPLIANCE, OPERATIONS or HTTP_READ.</param>
/// <param name="Summary">Human-readable sentence of what happened.</param>
/// <param name="ActorName">Name of the actor when the action happened ("System" for background jobs; null when unauthenticated).</param>
/// <param name="ActorRole">Manager, Worker, Admin or System.</param>
/// <param name="Changes">{ field: { old, new } } for configuration and state changes, otherwise null.</param>
/// <param name="ClientChannel">Web, Mobile, IoT or System.</param>
/// <param name="Status">SUCCESS, UNAUTHORIZED (401), FORBIDDEN (403) or FAILED.</param>
public sealed record AuditLogEntryResource(long Id, DateTime TimestampUtc, string EventType, string Category, string Summary,
    string? UserId, string? ActorName, string? ActorRole, string? TargetType, string? TargetId, string? TargetName,
    JsonElement? Changes, string ClientChannel, string? IpAddress, string Status, int StatusCode, string Action, string HttpMethod,
    string Path, string Resource, string? StoreId);

/// <summary>The store is unknown or not owned by the actor (indistinguishable on purpose).</summary>
public sealed class AuditStoreNotFoundException() : Exception("Store not found.");

public sealed class AuditLogQueryService(IAuditLogRepository repository, ExternalStoreAccessService stores)
{
    public async Task<PagedResult<AuditLogEntryResource>> Handle(GetStoreAuditLogsQuery query, CancellationToken ct)
    {
        if (query.Page < 1 || query.PageSize is < 1 or > 100 || (long)(query.Page - 1) * query.PageSize > int.MaxValue)
            throw new ArgumentException("page must be positive; pageSize must be between 1 and 100.");
        var action = query.Action?.Trim().ToUpperInvariant();
        var status = query.Status?.Trim().ToUpperInvariant();
        if (action != null && !AuditAction.All.Contains(action))
            throw new ArgumentException("action must be one of " + string.Join(", ", AuditAction.All) + ".");
        if (status != null && !AuditStatus.All.Contains(status))
            throw new ArgumentException("status must be one of " + string.Join(", ", AuditStatus.All) + ".");
        var interval = query.From == null && query.To == null ? null : ExplicitUtcInterval.Parse(query.From, query.To);
        var operatorId = string.IsNullOrWhiteSpace(query.OperatorId) ? null : query.OperatorId.Trim();
        if (operatorId is { Length: > 100 }) throw new ArgumentException("operatorId must contain at most 100 characters.");
        var resource = string.IsNullOrWhiteSpace(query.Resource) ? null : query.Resource.Trim();
        if (resource != null && (resource.Length > 100 || resource.Any(c => !(char.IsLetterOrDigit(c) || c is '-' or '/' or '{' or '}'))))
            throw new ArgumentException("resource may contain only letters, digits, '-', '/', '{' and '}' (at most 100 characters).");
        var category = string.IsNullOrWhiteSpace(query.Category) ? null : query.Category.Trim().ToUpperInvariant();
        if (category != null && !AuditCategories.All.Contains(category))
            throw new ArgumentException("category must be one of " + string.Join(", ", AuditCategories.All) + ".");
        var eventType = string.IsNullOrWhiteSpace(query.EventType) ? null : query.EventType.Trim().ToUpperInvariant();
        if (eventType != null && (eventType.Length > 60 || eventType.Any(c => !(char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_'))))
            throw new ArgumentException("eventType may contain only letters, digits and underscores (at most 60 characters).");
        if (!await stores.CanManage(query.Actor, query.StoreId, ct)) throw new AuditStoreNotFoundException();

        var (rows, total) = await repository.ListAsync(new AuditLogFilter(query.StoreId, interval?.FromUtc, interval?.ToUtc, action, status,
            operatorId, resource, category, query.IncludeReads, eventType), (query.Page - 1) * query.PageSize, query.PageSize, ct);
        return PagedResult<AuditLogEntryResource>.Of(rows.Select(Resource).ToList(), query.Page, query.PageSize, total);
    }

    private static AuditLogEntryResource Resource(AuditLogEntry e) => new(e.Id, e.TimestampUtc, e.EventType, e.Category, e.Summary, e.UserId,
        e.ActorName, e.ActorRole, e.TargetType, e.TargetId, e.TargetName, ParseChanges(e.ChangesJson), e.ClientChannel, e.IpAddress, e.Status,
        e.StatusCode, e.Action, e.HttpMethod, e.Path, e.Resource, e.StoreId);

    private static JsonElement? ParseChanges(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { using var doc = JsonDocument.Parse(json); return doc.RootElement.Clone(); }
        catch (JsonException) { return null; }
    }
}
