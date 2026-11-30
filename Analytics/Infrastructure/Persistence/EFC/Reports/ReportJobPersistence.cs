using Hampcoders.Electrolink.API.Analytics.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.Analytics.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.Analytics.Infrastructure.Persistence.EFC.Reports;

public static class ReportJobMapping
{
    public static void MapReportJobs(this ModelBuilder model)
    {
        var j = model.Entity<ReportJob>();
        j.ToTable("report_jobs", "analytics"); j.HasKey(x => x.Id);
        j.Property(x => x.Id).HasMaxLength(37);
        j.Property(x => x.Kind).HasMaxLength(10).IsRequired();
        j.Property(x => x.StoreId).HasMaxLength(38).IsRequired();
        j.Property(x => x.RequestedByUserId).HasMaxLength(100).IsRequired();
        j.Property(x => x.Format).HasMaxLength(10).IsRequired();
        j.Property(x => x.Status).HasMaxLength(20).IsRequired();
        j.Property(x => x.ReportId).HasMaxLength(50);
        j.Property(x => x.LastError).HasMaxLength(500);
        j.HasIndex(x => new { x.StoreId, x.CreatedAtUtc });
        j.HasIndex(x => new { x.Status, x.NextAttemptAtUtc });
        j.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ReportJobRepository(ElectroLinkDbContext context) : IReportJobRepository
{
    private DbSet<ReportJob> Jobs => context.Set<ReportJob>();

    public void Add(ReportJob job) => Jobs.Add(job);

    public Task<ReportJob?> Find(string storeId, string jobId, CancellationToken ct) =>
        Jobs.SingleOrDefaultAsync(j => j.Id == jobId && j.StoreId == storeId, ct);

    public Task<ReportJob?> FindById(string jobId, CancellationToken ct) => Jobs.SingleOrDefaultAsync(j => j.Id == jobId, ct);

    public Task<List<ReportJob>> Active(string storeId, string kind, CancellationToken ct) =>
        Jobs.Where(j => j.StoreId == storeId && j.Kind == kind && (j.Status == ReportJobStatus.Queued || j.Status == ReportJobStatus.Processing))
            .ToListAsync(ct);

    public async Task<(List<ReportJob> Rows, int Total)> List(string storeId, string? kind, string? status, int skip, int take, CancellationToken ct)
    {
        var query = Jobs.AsNoTracking().Where(j => j.StoreId == storeId);
        if (kind != null) query = query.Where(j => j.Kind == kind);
        if (status != null) query = query.Where(j => j.Status == status);
        var total = await query.CountAsync(ct);
        var rows = total <= skip ? [] : await query.OrderByDescending(j => j.CreatedAtUtc).ThenBy(j => j.Id).Skip(skip).Take(take).ToListAsync(ct);
        return (rows, total);
    }

    public async Task<string?> ClaimNext(DateTime nowUtc, CancellationToken ct)
    {
        var candidate = await Jobs.AsNoTracking()
            .Where(j => j.Status == ReportJobStatus.Queued && j.NextAttemptAtUtc <= nowUtc)
            .OrderBy(j => j.NextAttemptAtUtc).ThenBy(j => j.CreatedAtUtc).Select(j => j.Id).FirstOrDefaultAsync(ct);
        if (candidate == null) return null;
        // Conditional update: only one worker can move the job out of QUEUED.
        var claimed = await Jobs.Where(j => j.Id == candidate && j.Status == ReportJobStatus.Queued).ExecuteUpdateAsync(s => s
            .SetProperty(j => j.Status, ReportJobStatus.Processing)
            .SetProperty(j => j.Attempts, j => j.Attempts + 1)
            .SetProperty(j => j.StartedAtUtc, (DateTime?)nowUtc), ct);
        return claimed == 1 ? candidate : null;
    }

    public Task<int> RequeueInterrupted(DateTime nowUtc, CancellationToken ct) =>
        Jobs.Where(j => j.Status == ReportJobStatus.Processing).ExecuteUpdateAsync(s => s
            .SetProperty(j => j.Status, ReportJobStatus.Queued).SetProperty(j => j.NextAttemptAtUtc, nowUtc), ct);

    public void DiscardChanges() => context.ChangeTracker.Clear();

    public Task Save(CancellationToken ct) => context.SaveChangesAsync(ct);
}
