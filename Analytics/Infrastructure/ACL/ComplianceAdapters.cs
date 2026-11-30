using Hampcoders.Electrolink.API.AlertManagement.Interfaces.ACL;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.EnergyMaintenance.Interfaces.ACL;
using Hampcoders.Electrolink.API.Profiles.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.Analytics.Infrastructure.ACL;

/// <summary>Anti-corruption adapter over the Alert Management history ACL.</summary>
public sealed class AlertManagementComplianceAdapter(IStoreAlertHistoryFacade alerts) : IComplianceAlertPort
{
    public async Task<IReadOnlyList<SafetyAlertRecord>> History(string storeId, DateTime fromUtc, DateTime toUtc, bool criticalOnly, CancellationToken ct) =>
        (await alerts.History(storeId, fromUtc, toUtc, criticalOnly, ct)).Select(a => new SafetyAlertRecord(a.AlertId, a.EquipmentId, a.EquipmentName,
            a.AreaName, a.AnomalyType, a.Severity, a.Status, a.CreatedAtUtc, a.AcknowledgedAtUtc, a.AssignedAtUtc, a.AssignedTechnicianName,
            a.ResolvedAtUtc, a.ResolvedByUserId, a.ResolutionNotes, a.OnDutyWorkerName)).ToList();
}

/// <summary>Anti-corruption adapter over the Electrical Monitoring live status ACL.</summary>
public sealed class SensorCoverageAdapter(Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.ACL.IEquipmentLiveStatusFacade live)
    : ISensorCoveragePort
{
    public async Task<IReadOnlyList<EquipmentSupervision>> Supervision(Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects.UserId actor,
        string storeId, CancellationToken ct) =>
        (await live.StoreStatus(actor, storeId, ct)).Equipment.Select(e => new EquipmentSupervision(e.EquipmentId, e.Name, e.AreaName,
            !e.HasSensor ? "NO_SENSOR"
            : e.OperationalState is "NORMAL" or "ANOMALY" ? "MONITORED"
            : "SILENT")).ToList();
}

/// <summary>Anti-corruption adapter over the Energy &amp; Maintenance certificate ACL.</summary>
public sealed class CertificateStatusAdapter(IMaintenanceCertificateFacade certificates) : ICertificateStatusPort
{
    public async Task<IReadOnlyDictionary<string, CertificateStatus>> LatestByEquipment(string storeId, DateTime nowUtc, CancellationToken ct) =>
        (await certificates.LatestByEquipment(storeId, nowUtc, ct)).ToDictionary(kv => kv.Key, kv => new CertificateStatus(kv.Value.EquipmentId,
            kv.Value.CertificationNumber, kv.Value.TechnicianName, kv.Value.IssuedAtUtc, kv.Value.ExpiresAtUtc, kv.Value.Urgency, kv.Value.IsValid));
}

/// <summary>Anti-corruption adapter over the Profiles signature ACL.</summary>
public sealed class ComplianceSignatureAdapter(IComplianceSignatureFacade signatures) : IComplianceSignaturePort
{
    public async Task<(string SignatureId, OhsSignature Signature)?> LatestSignature(string storeId, CancellationToken ct) =>
        await signatures.LatestSignature(storeId, ct) is { } s
            ? (s.SignatureId, new OhsSignature(s.SignerName, s.SignerTitle, s.SignedAtUtc, s.ImagePng))
            : null;
}
