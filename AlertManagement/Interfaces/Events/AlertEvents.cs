using MediatR;

namespace Hampcoders.Electrolink.API.AlertManagement.Interfaces.Events;

/// <summary>Published after commit when an alert is created (sensor detection or staff report).</summary>
/// <param name="Source">TELEMETRY or MANUAL_REPORT.</param>
public sealed record AlertRaised(string AlertId, string StoreId, string EquipmentId, string AnomalyType, string Severity, string Source,
    bool IsCriticalLeakage, DateTime CreatedAtUtc) : INotification;
