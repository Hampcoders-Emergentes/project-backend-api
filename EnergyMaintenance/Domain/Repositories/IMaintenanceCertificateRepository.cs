using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Repositories;

/// <summary>Maintenance certificates of stores; callers authorize the store first (except the expiry job).</summary>
public interface IMaintenanceCertificateRepository
{
    void Add(EquipmentMaintenanceCertificate certificate);
    Task<bool> CertificateNumberExists(string equipmentId, string certificationNumber, CancellationToken ct);
    /// <summary>Certificates of the store (optionally one equipment), latest expiry first.</summary>
    Task<List<EquipmentMaintenanceCertificate>> Certificates(string storeId, CancellationToken ct, string? equipmentId = null);
    /// <summary>Tracked certificates of any store expiring before the given time (expiry job).</summary>
    Task<List<EquipmentMaintenanceCertificate>> CertificatesExpiringBefore(DateTime limitUtc, int take, CancellationToken ct);
    Task Save(CancellationToken ct);
}
