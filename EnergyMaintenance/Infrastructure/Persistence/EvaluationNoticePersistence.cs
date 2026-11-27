using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.Persistence;

public static class EvaluationNoticeMapping
{
    public static void MapEvaluationNotices(this ModelBuilder model)
    {
        var n = model.Entity<EvaluationNotice>();
        n.ToTable("evaluation_notices", "maintenance");
        n.HasKey(x => x.Id);
        n.Property(x => x.Id).HasMaxLength(40);
        n.Property(x => x.StoreId).HasMaxLength(64).IsRequired();
        n.Property(x => x.Kind).HasMaxLength(20).IsRequired();
        n.Property(x => x.Key).HasMaxLength(160).IsRequired();
        n.HasIndex(x => new { x.StoreId, x.Kind, x.Key }).IsUnique();
        n.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class EvaluationNoticeRepository(ElectroLinkDbContext context) : IEvaluationNoticeRepository
{
    public Task<bool> Exists(string storeId, string kind, string key, CancellationToken ct) =>
        context.Set<EvaluationNotice>().AnyAsync(n => n.StoreId == storeId && n.Kind == kind && n.Key == key, ct);
    public void Add(EvaluationNotice notice) => context.Set<EvaluationNotice>().Add(notice);
    public Task Save(CancellationToken ct) => context.SaveChangesAsync(ct);
}
