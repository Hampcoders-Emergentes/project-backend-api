using Hampcoders.Electrolink.API.EnergyMaintenance.Application;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Repositories;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Interfaces.ACL;

/// <param name="Urgency">VALID, EXPIRES_WITHIN_30_DAYS, EXPIRES_WITHIN_15_DAYS or EXPIRED.</param>
public sealed record EquipmentCertificateStatus(string EquipmentId, string CertificationNumber, string TechnicianName, DateTime IssuedAtUtc,
    DateTime ExpiresAtUtc, string Urgency, bool IsValid);

/// <summary>Public ACL of Energy &amp; Maintenance: the certificate currently in force per equipment (internal callers).</summary>
public interface IMaintenanceCertificateFacade
{
    Task<IReadOnlyDictionary<string, EquipmentCertificateStatus>> LatestByEquipment(string storeId, DateTime nowUtc, CancellationToken ct);
}

public sealed class MaintenanceCertificateFacade(IMaintenanceCertificateRepository certificates) : IMaintenanceCertificateFacade
{
    public async Task<IReadOnlyDictionary<string, EquipmentCertificateStatus>> LatestByEquipment(string storeId, DateTime nowUtc, CancellationToken ct) =>
        MaintenanceCertificateService.LatestPerEquipment(await certificates.Certificates(storeId, ct)).ToDictionary(kv => kv.Key,
            kv => new EquipmentCertificateStatus(kv.Key, kv.Value.CertificationNumber, kv.Value.TechnicianName, kv.Value.IssuedAtUtc,
                kv.Value.ExpiresAtUtc, kv.Value.UrgencyAt(nowUtc), kv.Value.IsValidAt(nowUtc)));
}
