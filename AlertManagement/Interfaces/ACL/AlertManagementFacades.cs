using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.AlertManagement.Interfaces.ACL;

/// <summary>What external channels need to describe an alert.</summary>
public sealed record AlertSummary(string AlertId, string EquipmentId, string EquipmentName, string AreaName, string StoreName,
    string AnomalyType, string Severity, bool IsCriticalLeakage, string? ReportCategory, string? Description, DateTime CapturedAtUtc);

public sealed record EquipmentOpenAlerts(int Critical, int NonCritical);

/// <summary>Public ACL of Alert Management for Notifications (internal callers, no authorization).</summary>
public interface IAlertDescriptionFacade
{
    Task<AlertSummary?> Describe(string alertId, CancellationToken ct);
}

/// <summary>Public ACL of Alert Management: open alerts per equipment of an actor's store.</summary>
public interface IStoreAlertSummaryFacade
{
    Task<IReadOnlyDictionary<string, EquipmentOpenAlerts>> OpenAlertsByEquipment(UserId actor, string storeId, CancellationToken ct);
}

public sealed class AlertManagementFacade(IAlertRepository alerts) : IAlertDescriptionFacade, IStoreAlertSummaryFacade
{
    public async Task<AlertSummary?> Describe(string alertId, CancellationToken ct)
    {
        var d = await alerts.Describe(alertId, ct);
        if (d == null) return null;
        var a = d.Alert;
        return new(a.Id, a.EquipmentId, d.EquipmentName, d.AreaName, d.StoreName, a.AnomalyType, a.Severity, a.IsCriticalLeakage,
            a.ReportCategory, a.Description, a.CapturedAtUtc);
    }

    public async Task<IReadOnlyDictionary<string, EquipmentOpenAlerts>> OpenAlertsByEquipment(UserId actor, string storeId, CancellationToken ct) =>
        (await alerts.OpenCountsByEquipment(actor, storeId, ct)).ToDictionary(kv => kv.Key, kv => new EquipmentOpenAlerts(kv.Value.Critical, kv.Value.NonCritical));
}
