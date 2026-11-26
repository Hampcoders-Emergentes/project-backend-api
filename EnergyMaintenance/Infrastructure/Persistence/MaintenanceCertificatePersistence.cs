using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.Persistence;

public static class MaintenanceCertificateMapping
{
    public static void MapMaintenanceCertificates(this ModelBuilder model)
    {
        var m = model.Entity<EquipmentMaintenanceCertificate>();
        m.ToTable("maintenance_certificates", "store_management"); m.HasKey(x => x.Id);
        m.Property(x => x.Id).HasMaxLength(37);
        m.Property(x => x.StoreId).HasMaxLength(38).IsRequired();
        m.Property(x => x.EquipmentId).HasMaxLength(42).IsRequired();
        m.Property(x => x.TechnicianName).HasMaxLength(120).IsRequired();
        m.Property(x => x.CertificationNumber).HasMaxLength(60).IsRequired();
        m.Property(x => x.WorkDescription).HasMaxLength(1000);
        m.Property(x => x.DocumentFileUrl).HasMaxLength(500);
        m.Property(x => x.RegisteredByUserId).HasMaxLength(100).IsRequired();
        m.HasIndex(x => new { x.EquipmentId, x.CertificationNumber }).IsUnique();
        m.HasIndex(x => new { x.StoreId, x.ExpiresAtUtc });
        m.HasIndex(x => x.ExpiresAtUtc);
        m.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
        m.HasOne<ElectricalEquipment>().WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class MaintenanceCertificateRepository(ElectroLinkDbContext context) : IMaintenanceCertificateRepository
{
    public void Add(EquipmentMaintenanceCertificate certificate) => context.Set<EquipmentMaintenanceCertificate>().Add(certificate);
    public Task<bool> CertificateNumberExists(string equipmentId, string certificationNumber, CancellationToken ct) =>
        context.Set<EquipmentMaintenanceCertificate>().AnyAsync(c => c.EquipmentId == equipmentId && c.CertificationNumber == certificationNumber, ct);
    public Task<List<EquipmentMaintenanceCertificate>> Certificates(string storeId, CancellationToken ct, string? equipmentId = null) =>
        context.Set<EquipmentMaintenanceCertificate>().AsNoTracking()
            .Where(c => c.StoreId == storeId && (equipmentId == null || c.EquipmentId == equipmentId))
            .OrderByDescending(c => c.ExpiresAtUtc).ThenBy(c => c.Id).ToListAsync(ct);
    public Task<List<EquipmentMaintenanceCertificate>> CertificatesExpiringBefore(DateTime limitUtc, int take, CancellationToken ct) =>
        context.Set<EquipmentMaintenanceCertificate>()
            .Where(c => c.ExpiresAtUtc <= limitUtc && (c.LastExpiryNoticeDays == null || c.LastExpiryNoticeDays > 0))
            .OrderBy(c => c.ExpiresAtUtc).Take(take).ToListAsync(ct);
    public Task Save(CancellationToken ct) => context.SaveChangesAsync(ct);
}
