using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.IAM.Infrastructure.Auditing;

public static class AuditLogMapping
{
    /// <summary>Stored with the store data it refers to; no foreign keys, so entries outlive what they describe.</summary>
    public static void MapAuditLog(this ModelBuilder model)
    {
        var a = model.Entity<AuditLogEntry>();
        a.ToTable("audit_log_entries", "audit"); a.HasKey(x => x.Id);
        a.Property(x => x.Id).UseIdentityByDefaultColumn();
        a.Property(x => x.UserId).HasMaxLength(100); a.Property(x => x.StoreId).HasMaxLength(38);
        a.Property(x => x.Action).HasMaxLength(20).IsRequired(); a.Property(x => x.Resource).HasMaxLength(300).IsRequired();
        a.Property(x => x.HttpMethod).HasMaxLength(10).IsRequired(); a.Property(x => x.Path).HasMaxLength(500).IsRequired();
        a.Property(x => x.Status).HasMaxLength(20).IsRequired(); a.Property(x => x.IpAddress).HasMaxLength(45);
        a.Property(x => x.EventType).HasMaxLength(60).IsRequired(); a.Property(x => x.Category).HasMaxLength(20).IsRequired();
        a.Property(x => x.Summary).HasMaxLength(500).IsRequired(); a.Property(x => x.ActorName).HasMaxLength(150);
        a.Property(x => x.ActorRole).HasMaxLength(20); a.Property(x => x.TargetType).HasMaxLength(40);
        a.Property(x => x.TargetId).HasMaxLength(100); a.Property(x => x.TargetName).HasMaxLength(200);
        a.Property(x => x.ChangesJson).HasColumnType("jsonb"); a.Property(x => x.ClientChannel).HasMaxLength(10).IsRequired();
        a.HasIndex(x => new { x.StoreId, x.TimestampUtc });
        a.HasIndex(x => new { x.StoreId, x.Category, x.TimestampUtc });
        a.HasIndex(x => new { x.UserId, x.TimestampUtc });
    }
}

public sealed class AuditLogRepository(ElectroLinkDbContext context) : IAuditLogRepository
{
    public async Task AppendAsync(IReadOnlyCollection<AuditLogEntry> entries, CancellationToken ct)
    {
        context.Set<AuditLogEntry>().AddRange(entries);
        await context.SaveChangesAsync(ct);
    }

    public async Task<(List<AuditLogEntry> Rows, int Total)> ListAsync(AuditLogFilter filter, int skip, int take, CancellationToken ct)
    {
        var query = Filtered(filter);
        var total = await query.CountAsync(ct);
        var rows = total <= skip ? [] : await query.OrderByDescending(e => e.TimestampUtc).ThenByDescending(e => e.Id).Skip(skip).Take(take).ToListAsync(ct);
        return (rows, total);
    }

    private IQueryable<AuditLogEntry> Filtered(AuditLogFilter filter)
    {
        var query = context.Set<AuditLogEntry>().AsNoTracking().Where(e => e.StoreId == filter.StoreId);
        if (filter.FromUtc.HasValue) query = query.Where(e => e.TimestampUtc >= filter.FromUtc.Value);
        if (filter.ToUtc.HasValue) query = query.Where(e => e.TimestampUtc < filter.ToUtc.Value);
        if (filter.Action != null) query = query.Where(e => e.Action == filter.Action);
        if (filter.Status != null) query = query.Where(e => e.Status == filter.Status);
        if (filter.OperatorId != null) query = query.Where(e => e.UserId == filter.OperatorId);
        if (filter.Resource != null) query = query.Where(e => EF.Functions.ILike(e.Resource, "%" + filter.Resource + "%"));
        if (filter.Category != null) query = query.Where(e => e.Category == filter.Category);
        else if (!filter.IncludeReads) query = query.Where(e => e.Category != "HTTP_READ");
        if (filter.EventType != null) query = query.Where(e => e.EventType == filter.EventType);
        return query;
    }
}
