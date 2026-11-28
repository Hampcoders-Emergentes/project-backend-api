using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.Persistence;

public static class TechnicianMapping
{
    public static void MapTechnicians(this ModelBuilder model)
    {
        var t = model.Entity<Technician>();
        t.ToTable("technicians", "maintenance");
        t.HasKey(x => x.Id);
        t.Property(x => x.Id).HasMaxLength(40);
        t.Property(x => x.StoreId).HasMaxLength(64).IsRequired();
        t.Property(x => x.FullName).HasMaxLength(120).IsRequired();
        t.Property(x => x.Specialty).HasMaxLength(30).IsRequired();
        t.Property(x => x.Phone).HasMaxLength(30);
        t.Property(x => x.Email).HasMaxLength(160);
        t.Property(x => x.Company).HasMaxLength(120);
        t.Property(x => x.CertificationNumber).HasMaxLength(60);
        t.HasIndex(x => x.StoreId);
        t.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class TechnicianRepository(ElectroLinkDbContext context) : ITechnicianRepository
{
    public void Add(Technician technician) => context.Set<Technician>().Add(technician);
    public Task<Technician?> Find(string storeId, string technicianId, CancellationToken ct) =>
        context.Set<Technician>().SingleOrDefaultAsync(t => t.StoreId == storeId && t.Id == technicianId, ct);
    public Task<List<Technician>> ListByStore(string storeId, CancellationToken ct) =>
        context.Set<Technician>().Where(t => t.StoreId == storeId).OrderBy(t => t.FullName).ToListAsync(ct);
    public void Remove(Technician technician) => context.Set<Technician>().Remove(technician);
    public Task<bool> HasActiveAssignment(string technicianId, CancellationToken ct)
    {
        var active = Hampcoders.Electrolink.API.AlertManagement.Domain.AlertStatus.Active.ToArray();
        return context.Alerts.AsNoTracking().AnyAsync(a => a.AssignedTechnicianId == technicianId && active.Contains(a.Status), ct);
    }
    public Task Save(CancellationToken ct) => context.SaveChangesAsync(ct);
}
