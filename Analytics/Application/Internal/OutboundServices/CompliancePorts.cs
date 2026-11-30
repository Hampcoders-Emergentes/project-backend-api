using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Hampcoders.Electrolink.API.Analytics.Domain.Model.Compliance;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Analytics.Application.Internal.OutboundServices;

public sealed record ComplianceEquipment(string EquipmentId, string Name, string AreaName);
public sealed record ComplianceStoreProfile(string StoreId, string Name, string Address, int AreaCount, IReadOnlyList<ComplianceEquipment> Equipment);

/// <summary>Store identity and equipment as needed by compliance records and the OHS dossier (through the StoreAssets ACL).</summary>
public sealed class ComplianceStoreProfiles(IStoreAccessFacade stores)
{
    /// <exception cref="HierarchyNotFoundException">Store missing or not owned by the actor.</exception>
    public async Task<ComplianceStoreProfile> Profile(UserId actor, string storeId, CancellationToken ct)
    {
        var store = await stores.RequireStore(actor, storeId, ct);
        var equipment = await stores.ListEquipment(actor, storeId, ct);
        return new(store.StoreId, store.Name, store.Address, equipment.Select(e => e.AreaId).Distinct().Count(),
            equipment.Select(e => new ComplianceEquipment(e.EquipmentId, e.Name, e.AreaName)).ToList());
    }
}

/// <summary>Live supervision of one equipment: whether its sensor currently reports.</summary>
/// <param name="State">MONITORED, NO_SENSOR or SILENT (stale or missing telemetry).</param>
public sealed record EquipmentSupervision(string EquipmentId, string Name, string AreaName, string State);

/// <summary>Outbound port to Electrical Monitoring: which equipment of a store is actually supervised right now.</summary>
public interface ISensorCoveragePort
{
    Task<IReadOnlyList<EquipmentSupervision>> Supervision(UserId actor, string storeId, CancellationToken ct);
}

/// <summary>Safety alert of a store as recorded by AlertManagement.</summary>
public sealed record SafetyAlertRecord(string AlertId, string EquipmentId, string EquipmentName, string AreaName, string AnomalyType,
    string Severity, string Status, DateTime CreatedAtUtc, DateTime? AcknowledgedAtUtc, DateTime? AssignedAtUtc, string? AssignedTechnicianName,
    DateTime? ResolvedAtUtc, string? ResolvedByUserId, string? ResolutionNotes, string? OnDutyWorkerName);

/// <summary>Outbound port to AlertManagement: alert history of a store (the caller authorizes the store first).</summary>
public interface IComplianceAlertPort
{
    Task<IReadOnlyList<SafetyAlertRecord>> History(string storeId, DateTime fromUtc, DateTime toUtc, bool criticalOnly, CancellationToken ct);
}

/// <summary>Certificate in force for one equipment, as recorded by Energy &amp; Maintenance.</summary>
public sealed record CertificateStatus(string EquipmentId, string CertificationNumber, string TechnicianName, DateTime IssuedAtUtc,
    DateTime ExpiresAtUtc, string Urgency, bool IsValid);

/// <summary>Outbound port to Energy &amp; Maintenance: latest maintenance certificate per equipment of a store.</summary>
public interface ICertificateStatusPort
{
    Task<IReadOnlyDictionary<string, CertificateStatus>> LatestByEquipment(string storeId, DateTime nowUtc, CancellationToken ct);
}

/// <summary>Outbound port to Profiles &amp; Preferences: the manager signature in use for the store (null when none).</summary>
public interface IComplianceSignaturePort
{
    Task<(string SignatureId, OhsSignature Signature)?> LatestSignature(string storeId, CancellationToken ct);
}

public sealed record OhsCertificateLine(string EquipmentName, string AreaName, string? CertificationNumber, string? TechnicianName,
    DateTime? IssuedAtUtc, DateTime? ExpiresAtUtc, string Urgency);
public sealed record OhsSignature(string SignerName, string SignerTitle, DateTime SignedAtUtc, byte[] ImagePng);

/// <summary>Content of the occupational health and safety dossier, independent of the file format.</summary>
public sealed record OhsReportData(ComplianceStoreProfile Store, DateTime FromUtc, DateTime ToUtc, DateTime GeneratedAtUtc, string GeneratedByUserId,
    ComplianceScore Score, IReadOnlyList<WeeklySafetyChecklist> Checklists, IReadOnlyList<OhsCertificateLine> Certificates,
    IReadOnlyList<SafetyAlertRecord> ResolvedAlerts, int OpenCriticalAlerts, OhsSignature? Signature);

public sealed record GeneratedDocument(string FileName, string ContentType, byte[] Content);

/// <summary>Outbound port: renders the dossier into an audit-ready file.</summary>
public interface IOhsReportGenerator
{
    GeneratedDocument Generate(OhsReportData data);
}
