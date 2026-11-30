using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;

public static class AuditStatus
{
    public const string Success = "SUCCESS";
    /// <summary>The caller was not authenticated (401): missing, invalid, expired or revoked credentials.</summary>
    public const string Unauthorized = "UNAUTHORIZED";
    /// <summary>The caller was authenticated but not allowed (403).</summary>
    public const string Forbidden = "FORBIDDEN";
    /// <summary>The action was allowed but did not succeed (validation error, not found, failed sign-in, server error).</summary>
    public const string Failed = "FAILED";
    public static readonly IReadOnlyList<string> All = [Success, Unauthorized, Forbidden, Failed];
}

public static class AuditAction
{
    public const string Authenticate = "AUTHENTICATE";
    public const string Read = "READ";
    public const string Create = "CREATE";
    public const string Update = "UPDATE";
    public const string Delete = "DELETE";
    public static readonly IReadOnlyList<string> All = [Authenticate, Read, Create, Update, Delete];
}

/// <summary>Who acted on what, from where.</summary>
public static class AuditActorRoles
{
    public const string Manager = "Manager";
    public const string Worker = "Worker";
    public const string Admin = "Admin";
    public const string System = "System";
}

public static class AuditClientChannels
{
    public const string Web = "Web";
    public const string Mobile = "Mobile";
    public const string IoT = "IoT";
    public const string System = "System";
    public static readonly IReadOnlyList<string> All = [Web, Mobile, IoT, System];
}

/// <summary>Business description of an audit entry (see <c>AuditEvent</c>) plus the actor snapshot.</summary>
/// <param name="ChangesJson">JSON object <c>{ field: { old, new } }</c>, or null.</param>
public sealed record AuditDetails(string EventType, string Category, string Summary, string? ActorName, string? ActorRole,
    string? TargetType, string? TargetId, string? TargetName, string? ChangesJson, string ClientChannel);

/// <summary>Immutable record of one operational or security event of a store (or of an unattributed access attempt).</summary>
public sealed class AuditLogEntry
{
    public long Id { get; private set; }
    public string? UserId { get; private set; }
    public string? StoreId { get; private set; }
    public string Action { get; private set; } = null!;
    /// <summary>Route template of the endpoint (e.g. api/v1/stores/{storeId}/alerts), or the path when unrouted.</summary>
    public string Resource { get; private set; } = null!;
    public string HttpMethod { get; private set; } = null!;
    public string Path { get; private set; } = null!;
    public int StatusCode { get; private set; }
    public string Status { get; private set; } = null!;
    public string? IpAddress { get; private set; }
    public DateTime TimestampUtc { get; private set; }
    /// <summary>e.g. ALERT_ACKNOWLEDGED, THRESHOLD_UPDATED, ACCESS_DENIED.</summary>
    public string EventType { get; private set; } = null!;
    /// <summary>SECURITY, ALERTS, CONFIGURATION, COMPLIANCE, OPERATIONS or HTTP_READ.</summary>
    public string Category { get; private set; } = null!;
    /// <summary>Human-readable sentence of what happened.</summary>
    public string Summary { get; private set; } = null!;
    /// <summary>Full name of the actor when the action happened (it does not follow later renames).</summary>
    public string? ActorName { get; private set; }
    /// <summary>Manager, Worker, Admin or System; null for unauthenticated calls.</summary>
    public string? ActorRole { get; private set; }
    public string? TargetType { get; private set; }
    public string? TargetId { get; private set; }
    public string? TargetName { get; private set; }
    public string? ChangesJson { get; private set; }
    /// <summary>Web, Mobile, IoT or System.</summary>
    public string ClientChannel { get; private set; } = null!;
    private AuditLogEntry() { }

    public static AuditLogEntry Record(string? userId, string? storeId, string action, string resource, string httpMethod, string path,
        int statusCode, string status, string? ipAddress, DateTime timestampUtc, AuditDetails details)
    {
        if (!AuditAction.All.Contains(action)) throw new ArgumentException("Unknown audit action.");
        if (!AuditStatus.All.Contains(status)) throw new ArgumentException("Unknown audit status.");
        if (string.IsNullOrWhiteSpace(details.EventType) || string.IsNullOrWhiteSpace(details.Category) || string.IsNullOrWhiteSpace(details.Summary))
            throw new ArgumentException("Audit details require an event type, a category and a summary.");
        if (!AuditClientChannels.All.Contains(details.ClientChannel)) throw new ArgumentException("Unknown client channel.");
        return new()
        {
            UserId = Clip(userId, 100), StoreId = Clip(storeId, 38), Action = action, Resource = Clip(resource, 300)!,
            HttpMethod = Clip(httpMethod, 10)!, Path = Clip(path, 500)!, StatusCode = statusCode, Status = status,
            IpAddress = Clip(ipAddress, 45), TimestampUtc = timestampUtc,
            EventType = Clip(details.EventType, 60)!, Category = Clip(details.Category, 20)!, Summary = Clip(details.Summary, 500)!,
            ActorName = Clip(details.ActorName, 150), ActorRole = Clip(details.ActorRole, 20), TargetType = Clip(details.TargetType, 40),
            TargetId = Clip(details.TargetId, 100), TargetName = Clip(details.TargetName, 200), ChangesJson = details.ChangesJson,
            ClientChannel = details.ClientChannel
        };
    }

    /// <summary>Fills in the actor's name once it is resolved (before the entry is stored).</summary>
    public void SnapshotActorName(string? name)
    {
        if (ActorName == null && !string.IsNullOrWhiteSpace(name)) ActorName = Clip(name.Trim(), 150);
    }

    private static string? Clip(string? value, int max) => value == null ? null : value.Length <= max ? value : value[..max];
}
