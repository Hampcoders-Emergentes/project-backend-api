using Hampcoders.Electrolink.API.Analytics.Domain.Model.Compliance;
using Hampcoders.Electrolink.API.Analytics.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.Analytics.Infrastructure.Persistence.EFC.Compliance;

public static class ComplianceRecordsMapping
{
    private const string Schema = "store_management";

    /// <summary>Checklists and OHS reports live next to the store data they certify.</summary>
    public static void MapComplianceRecords(this ModelBuilder model)
    {
        var c = model.Entity<WeeklySafetyChecklist>();
        c.ToTable("weekly_safety_checklists", Schema); c.HasKey(x => x.Id);
        c.Property(x => x.Id).HasMaxLength(42);
        c.Property(x => x.StoreId).HasMaxLength(38).IsRequired();
        c.Property(x => x.InspectorStaffId).HasMaxLength(60).IsRequired();
        c.Property(x => x.InspectorName).HasMaxLength(120).IsRequired();
        c.Property(x => x.ItemsJson).HasColumnType("jsonb").IsRequired();
        c.Property(x => x.Status).HasMaxLength(20).IsRequired();
        c.Property(x => x.Observations).HasMaxLength(2000);
        c.Property(x => x.CreatedByUserId).HasMaxLength(100).IsRequired();
        c.Ignore(x => x.Items); c.Ignore(x => x.WeekLabel);
        c.HasIndex(x => new { x.StoreId, x.WeekStartDate });
        c.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);

        var i = model.Entity<ChecklistInspector>();
        i.ToTable("checklist_inspectors", Schema); i.HasKey(x => x.Id);
        i.Property(x => x.Id).HasMaxLength(42);
        i.Property(x => x.StoreId).HasMaxLength(38).IsRequired();
        i.Property(x => x.StaffCode).HasMaxLength(ChecklistInspector.StaffCodeMax).IsRequired();
        i.Property(x => x.StaffCodeKey).HasMaxLength(ChecklistInspector.StaffCodeMax).IsRequired();
        i.Property(x => x.FullName).HasMaxLength(ChecklistInspector.FullNameMax).IsRequired();
        i.Property(x => x.JobTitle).HasMaxLength(ChecklistInspector.JobTitleMax);
        i.HasIndex(x => new { x.StoreId, x.StaffCodeKey }).IsUnique();
        i.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);

        var r = model.Entity<OhsReport>();
        r.ToTable("ohs_reports", Schema); r.HasKey(x => x.Id);
        r.Property(x => x.Id).HasMaxLength(42);
        r.Property(x => x.StoreId).HasMaxLength(38).IsRequired();
        r.Property(x => x.RequestedByUserId).HasMaxLength(100).IsRequired();
        r.Property(x => x.FileName).HasMaxLength(200).IsRequired();
        r.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
        r.Property(x => x.Content).IsRequired();
        r.Property(x => x.SignatureId).HasMaxLength(42);
        r.HasIndex(x => new { x.StoreId, x.GeneratedAtUtc });
        r.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ComplianceRecordsRepository(ElectroLinkDbContext context) : IComplianceRecordsRepository
{
    public void Add(WeeklySafetyChecklist checklist) => context.Set<WeeklySafetyChecklist>().Add(checklist);
    public Task<WeeklySafetyChecklist?> FindChecklist(string storeId, string checklistId, CancellationToken ct) =>
        context.Set<WeeklySafetyChecklist>().SingleOrDefaultAsync(c => c.StoreId == storeId && c.Id == checklistId, ct);
    public Task<int> CountChecklists(string storeId, string? status, DateOnly? fromWeek, DateOnly? toWeek, CancellationToken ct) =>
        Checklists(storeId, status, fromWeek, toWeek).CountAsync(ct);

    private IQueryable<WeeklySafetyChecklist> Checklists(string storeId, string? status, DateOnly? fromWeek, DateOnly? toWeek)
    {
        var query = context.Set<WeeklySafetyChecklist>().AsNoTracking().Where(c => c.StoreId == storeId);
        if (status != null) query = query.Where(c => c.Status == status);
        if (fromWeek != null) query = query.Where(c => c.WeekStartDate >= fromWeek.Value);
        if (toWeek != null) query = query.Where(c => c.WeekStartDate <= toWeek.Value);
        return query;
    }

    public Task<List<WeeklySafetyChecklist>> ListChecklists(string storeId, string? status, DateOnly? fromWeek, DateOnly? toWeek, int skip, int take,
        CancellationToken ct)
    {
        return Checklists(storeId, status, fromWeek, toWeek).OrderByDescending(c => c.WeekStartDate).ThenByDescending(c => c.UpdatedAtUtc).ThenBy(c => c.Id).Skip(skip).Take(take).ToListAsync(ct);
    }



    public void Add(ChecklistInspector inspector) => context.Set<ChecklistInspector>().Add(inspector);
    public Task<ChecklistInspector?> FindInspector(string storeId, string inspectorId, CancellationToken ct) =>
        context.Set<ChecklistInspector>().SingleOrDefaultAsync(i => i.StoreId == storeId && i.Id == inspectorId, ct);
    public Task<List<ChecklistInspector>> ListInspectors(string storeId, CancellationToken ct) =>
        context.Set<ChecklistInspector>().Where(i => i.StoreId == storeId).OrderByDescending(i => i.IsDefault).ThenBy(i => i.FullName).ThenBy(i => i.Id)
            .ToListAsync(ct);
    public void Remove(ChecklistInspector inspector) => context.Set<ChecklistInspector>().Remove(inspector);

    public void Add(OhsReport report) => context.Set<OhsReport>().Add(report);
    public Task<OhsReport?> FindReport(string storeId, string reportId, CancellationToken ct) =>
        context.Set<OhsReport>().AsNoTracking().SingleOrDefaultAsync(r => r.StoreId == storeId && r.Id == reportId, ct);
    public async Task<List<OhsReport>> ListReports(string storeId, int take, CancellationToken ct)
    {
        // Project without the file content, then rebuild lightweight entities for the caller.
        var rows = await context.Set<OhsReport>().AsNoTracking().Where(r => r.StoreId == storeId)
            .OrderByDescending(r => r.GeneratedAtUtc).ThenBy(r => r.Id).Take(take)
            .Select(r => new { r.Id, r.StoreId, r.RequestedByUserId, r.FileName, r.ContentType, r.SizeBytes, r.FromUtc, r.ToUtc,
                r.GeneratedAtUtc, r.ComplianceScore, r.SignatureId }).ToListAsync(ct);
        return rows.Select(r => OhsReport.Restore(r.Id, r.StoreId, r.RequestedByUserId, r.FileName, r.ContentType, r.SizeBytes, r.FromUtc,
            r.ToUtc, r.GeneratedAtUtc, r.ComplianceScore, r.SignatureId)).ToList();
    }

    public Task Save(CancellationToken ct) => context.SaveChangesAsync(ct);
}
