using Hampcoders.Electrolink.API.EnergyMaintenance.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.AlertManagement.Application;

/// <summary>The selected technician is unavailable; the alert stays in its current (pending) status.</summary>
public sealed class TechnicianUnavailableException(string technicianId, IReadOnlyList<TechnicianContact> alternatives)
    : Exception("The selected technician is unavailable. Choose one of the suggested alternatives.")
{
    public string TechnicianId { get; } = technicianId;
    public IReadOnlyList<TechnicianContact> Alternatives { get; } = alternatives;
}

/// <summary>Only resolved alerts can be archived: an active alert must stay visible.</summary>
public sealed class AlertNotResolvedException(string alertId, string status) : Exception("Only resolved alerts can be archived.")
{
    public string AlertId { get; } = alertId;
    public string Status { get; } = status;
}

/// <summary>The alert was already resolved; the attempt is linked to the existing case.</summary>
public sealed class AlertAlreadyResolvedException(string alertId, DateTime? resolvedAtUtc)
    : Exception("The alert is already resolved.")
{
    public string AlertId { get; } = alertId;
    public DateTime? ResolvedAtUtc { get; } = resolvedAtUtc;
}

/// <summary>Target resolution window sent to the technician: critical alerts 4 hours, others 48 hours.</summary>
public static class ResolutionWindow
{
    public static TimeSpan For(bool isCritical) => isCritical ? TimeSpan.FromHours(4) : TimeSpan.FromHours(48);
}
