namespace Hampcoders.Electrolink.API.AlertManagement.Domain;

/// <summary>
///     A user's private decision to hide a resolved alert from their alert history. Per user: it never changes the alert, what the
///     manager sees, or the audit trail.
/// </summary>
public sealed class AlertArchive
{
    public string UserId { get; private set; } = null!;
    public string AlertId { get; private set; } = null!;
    public DateTime ArchivedAtUtc { get; private set; }
    private AlertArchive() { }

    public static AlertArchive Of(string userId, string alertId, DateTime nowUtc) =>
        new() { UserId = userId, AlertId = alertId, ArchivedAtUtc = nowUtc };
}

/// <summary>Which alerts of a user's history to list: not archived (default), only archived, or both.</summary>
public enum ArchiveMode { Exclude, Only, All }

/// <summary>Archive filter of one user, applied to an alert history query.</summary>
public sealed record AlertArchiveView(string UserId, ArchiveMode Mode);
