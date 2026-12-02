using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Microsoft.EntityFrameworkCore;
using UserId = Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects.UserId;
namespace Hampcoders.Electrolink.API.AlertManagement.Infrastructure;

// Shared transitional transaction boundary; no independent SaveChanges during materialization.
public sealed class AlertRepository(ElectroLinkDbContext context) : IAlertRepository
{
    public Task<Alert?> BySource(string bindingId, string readingId, CancellationToken ct)
    {
        var staged = context.Alerts.Local.SingleOrDefault(a => a.BindingId == bindingId && a.ReadingId == readingId);
        return staged != null ? Task.FromResult<Alert?>(staged) : context.Alerts.AsNoTracking().SingleOrDefaultAsync(a => a.BindingId == bindingId && a.ReadingId == readingId, ct);
    }
    public void Add(Alert alert) => context.Alerts.Add(alert);
    public async Task<Alert?> ActiveTelemetryDuplicate(string equipmentId, string anomalyType, string severity, DateTime capturedAtUtc,
        TimeSpan cooldown, CancellationToken ct)
    {
        var active = AlertStatus.Active.ToArray();
        var since = capturedAtUtc - cooldown;
        var until = capturedAtUtc + cooldown;
        // Staged in this unit of work (a batch replay can repeat the condition many times before the commit).
        var staged = context.Alerts.Local
            .Where(a => a.EquipmentId == equipmentId && a.Source == AlertSource.Telemetry && a.AnomalyType == anomalyType
                && a.Severity == severity && active.Contains(a.Status) && a.LastSeenAtUtc >= since && a.CapturedAtUtc <= until)
            .OrderByDescending(a => a.CapturedAtUtc).FirstOrDefault();
        if (staged != null) return staged;
        return await context.Alerts
            .Where(a => a.EquipmentId == equipmentId && a.Source == AlertSource.Telemetry && a.AnomalyType == anomalyType
                && a.Severity == severity && active.Contains(a.Status)
                && (a.LastDetectedAtUtc ?? a.CapturedAtUtc) >= since && a.CapturedAtUtc <= until)
            .OrderByDescending(a => a.CapturedAtUtc).FirstOrDefaultAsync(ct);
    }
    private IQueryable<Alert> Scoped(AlertScope scope) => Scoped(scope.Actor, scope.StoreId, scope.AreaId, scope.EquipmentId);
    // Scoped by the equipment's store ownership, so alerts reported by hand (no sensor binding) are included.
    private IQueryable<Alert> Scoped(UserId actor, string storeId, string? areaId, string? equipmentId) =>
        from alert in context.Alerts.AsNoTracking()
        join equipment in context.Equipment on alert.EquipmentId equals equipment.Id
        join area in context.Areas on equipment.AreaId equals area.Id
        join store in context.Stores on area.StoreId equals store.Id
        where (equipmentId == null || equipment.Id == equipmentId) && (areaId == null || area.Id == areaId) && store.Id == storeId
            && store.OwnerUserId == actor && alert.OwnerUserId == actor.Value
        select alert;
    public Task<Alert?> Find(AlertScope scope, string id, CancellationToken ct) => Scoped(scope).SingleOrDefaultAsync(a => a.Id == id, ct);
    public Task<(List<Alert> Rows, int Total)> List(AlertScope scope, string? status, string? severity, int skip, int take, CancellationToken ct,
        DateTime? fromUtc = null, DateTime? toUtc = null) => List(Scoped(scope), status, severity, skip, take, ct, fromUtc, toUtc);
    public Task<(List<Alert> Rows, int Total)> ListStore(StoreAlertScope scope, string? status, string? severity, int skip, int take, CancellationToken ct,
        DateTime? fromUtc = null, DateTime? toUtc = null, AlertArchiveView? archive = null)
    {
        var scoped = Scoped(scope.Actor, scope.StoreId, null, scope.EquipmentId);
        if (archive is { Mode: not ArchiveMode.All })
        {
            var userId = archive.UserId;
            var archived = context.Set<AlertArchive>().AsNoTracking().Where(x => x.UserId == userId).Select(x => x.AlertId);
            scoped = archive.Mode == ArchiveMode.Only ? scoped.Where(a => archived.Contains(a.Id)) : scoped.Where(a => !archived.Contains(a.Id));
        }
        return List(scoped, status, severity, skip, take, ct, fromUtc, toUtc);
    }
    public async Task Archive(string userId, string alertId, DateTime nowUtc, CancellationToken ct)
    {
        if (await context.Set<AlertArchive>().AnyAsync(x => x.UserId == userId && x.AlertId == alertId, ct)) return;
        context.Set<AlertArchive>().Add(AlertArchive.Of(userId, alertId, nowUtc));
    }
    public async Task Unarchive(string userId, string alertId, CancellationToken ct)
    {
        var row = await context.Set<AlertArchive>().SingleOrDefaultAsync(x => x.UserId == userId && x.AlertId == alertId, ct);
        if (row != null) context.Set<AlertArchive>().Remove(row);
    }
    private static async Task<(List<Alert> Rows, int Total)> List(IQueryable<Alert> scoped, string? status, string? severity, int skip, int take, CancellationToken ct, DateTime? fromUtc, DateTime? toUtc)
    {
        var query = scoped.Where(a => (status == null || a.Status == status) && (severity == null || a.Severity == severity));
        if (fromUtc.HasValue) query = query.Where(a => a.CreatedAtUtc >= fromUtc.Value);
        if (toUtc.HasValue) query = query.Where(a => a.CreatedAtUtc < toUtc.Value);
        var total = await query.CountAsync(ct);
        var rows = total <= skip ? [] : await query.OrderByDescending(a => a.CreatedAtUtc).ThenBy(a => a.Id).Skip(skip).Take(take).ToListAsync(ct);
        return (rows, total);
    }
    public async Task<Dictionary<string, (int Critical, int NonCritical)>> OpenCountsByEquipment(UserId actor, string storeId, CancellationToken ct)
    {
        var active = AlertStatus.Active.ToArray();
        var rows = await Scoped(actor, storeId, null, null).Where(a => active.Contains(a.Status))
            .GroupBy(a => new { a.EquipmentId, a.Severity })
            .Select(g => new { g.Key.EquipmentId, g.Key.Severity, Count = g.Count() }).ToListAsync(ct);
        return rows.GroupBy(r => r.EquipmentId).ToDictionary(g => g.Key,
            g => (g.Where(r => r.Severity == "CRITICAL").Sum(r => r.Count), g.Where(r => r.Severity != "CRITICAL").Sum(r => r.Count)));
    }
    public Task<string?> StoreIdOfEquipment(string equipmentId, CancellationToken ct) =>
        (from e in context.Equipment.AsNoTracking() join a in context.Areas.AsNoTracking() on e.AreaId equals a.Id
         where e.Id == equipmentId select (string?)a.StoreId).SingleOrDefaultAsync(ct);
    public Task<List<Alert>> ListActivePage(StoreAlertScope scope, long upToSequence, ActiveAlertPosition? after, int take, CancellationToken ct)
    {
        var active = AlertStatus.Active.ToArray();
        var query = Scoped(scope.Actor, scope.StoreId, null, scope.EquipmentId)
            .Where(a => active.Contains(a.Status) && a.Sequence <= upToSequence);
        if (after != null)
        {
            var t = after.CreatedAtUtc;
            var id = after.AlertId;
            // Same column collation for the comparison and the ORDER BY below, so the keyset and the order always agree.
            query = after.SeverityRank == 0
                ? query.Where(a => a.Severity != "CRITICAL"
                                   || a.CreatedAtUtc < t || (a.CreatedAtUtc == t && string.Compare(a.Id, id) > 0))
                : query.Where(a => a.Severity != "CRITICAL"
                                   && (a.CreatedAtUtc < t || (a.CreatedAtUtc == t && string.Compare(a.Id, id) > 0)));
        }
        return query.OrderBy(a => a.Severity == "CRITICAL" ? 0 : 1).ThenByDescending(a => a.CreatedAtUtc).ThenBy(a => a.Id)
            .Take(take).ToListAsync(ct);
    }
    public Task<bool> HasActiveCriticalLeakage(StoreAlertScope scope, CancellationToken ct)
    {
        var active = AlertStatus.Active.ToArray();
        return Scoped(scope.Actor, scope.StoreId, null, scope.EquipmentId)
            .AnyAsync(a => active.Contains(a.Status) && a.Severity == "CRITICAL" && a.AnomalyType == AlertAnomalyType.CurrentLeakage, ct);
    }
    public Task<Alert?> OpenManualReport(string equipmentId, CancellationToken ct) => context.Alerts
        .Where(a => a.EquipmentId == equipmentId && a.Source == AlertSource.ManualReport && a.Status != AlertStatus.Resolved)
        .OrderByDescending(a => a.CreatedAtUtc).FirstOrDefaultAsync(ct);
    public Task<Alert?> ActiveOfType(string equipmentId, string anomalyType, CancellationToken ct)
    {
        var active = AlertStatus.Active.ToArray();
        var staged = context.Alerts.Local.Where(a => a.EquipmentId == equipmentId && a.AnomalyType == anomalyType
            && a.Source == AlertSource.Telemetry && active.Contains(a.Status)).OrderByDescending(a => a.CreatedAtUtc).FirstOrDefault();
        return staged != null ? Task.FromResult<Alert?>(staged) : context.Alerts
            .Where(a => a.EquipmentId == equipmentId && a.AnomalyType == anomalyType && a.Source == AlertSource.Telemetry && active.Contains(a.Status))
            .OrderByDescending(a => a.CreatedAtUtc).FirstOrDefaultAsync(ct);
    }
    public Task<Alert?> FindInStore(UserId actor, string storeId, string alertId, CancellationToken ct) =>
        Scoped(actor, storeId, null, null).SingleOrDefaultAsync(a => a.Id == alertId, ct);
    public Task<Alert?> FindById(string id, CancellationToken ct) => context.Alerts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, ct);
    public Task<AlertDescription?> Describe(string id, CancellationToken ct) =>
        (from alert in context.Alerts.AsNoTracking()
         join equipment in context.Equipment.AsNoTracking() on alert.EquipmentId equals equipment.Id
         join area in context.Areas.AsNoTracking() on equipment.AreaId equals area.Id
         join store in context.Stores.AsNoTracking() on area.StoreId equals store.Id
         where alert.Id == id
         select new AlertDescription(alert, store.Name, area.Name, equipment.Name)).SingleOrDefaultAsync(ct);
    public async Task Acknowledge(AlertScope scope, string id, DateTime now, CancellationToken ct, string? acknowledgedBy = null)
    {
        var by = acknowledgedBy ?? scope.Actor.Value;
        now = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, DateTimeKind.Utc);
        // The bulk update bypasses SaveChanges, so the change sequence is allocated here, in the same transaction.
        var own = context.Database.CurrentTransaction == null ? await context.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var sequence = await AlertSequencer.Allocate(context.Database, scope.StoreId, 1, ct);
            // Single conditional SQL statement: first acknowledgement wins, including concurrent requests.
            var updated = await Scoped(scope).Where(a => a.Id == id && a.Status == AlertStatus.Open).ExecuteUpdateAsync(setters => setters
                .SetProperty(a => a.Status, AlertStatus.Acknowledged).SetProperty(a => a.AcknowledgedByUserId, by)
                .SetProperty(a => a.AcknowledgedAtUtc, (DateTime?)now).SetProperty(a => a.Sequence, sequence), ct);
            if (own == null) return;
            // Nothing changed (already acknowledged): give the sequence back instead of leaving a gap.
            if (updated > 0) await own.CommitAsync(ct);
            else await own.RollbackAsync(ct);
        }
        finally
        {
            if (own != null) await own.DisposeAsync();
        }
    }
    public async Task<(Alert Alert, string StoreId)?> FindForUpdate(UserId actor, string id, CancellationToken ct)
    {
        var row = await (from alert in context.Alerts
                         join equipment in context.Equipment on alert.EquipmentId equals equipment.Id
                         join area in context.Areas on equipment.AreaId equals area.Id
                         join store in context.Stores on area.StoreId equals store.Id
                         where alert.Id == id && store.OwnerUserId == actor && alert.OwnerUserId == actor.Value
                         select new { alert, StoreId = store.Id }).SingleOrDefaultAsync(ct);
        return row == null ? null : (row.alert, row.StoreId);
    }
    public Task<List<StoreAlertRecord>> History(string storeId, DateTime fromUtc, DateTime toUtc, CancellationToken ct, string? severity = null) =>
        (from alert in context.Alerts.AsNoTracking()
         join equipment in context.Equipment.AsNoTracking() on alert.EquipmentId equals equipment.Id
         join area in context.Areas.AsNoTracking() on equipment.AreaId equals area.Id
         where area.StoreId == storeId && alert.CreatedAtUtc >= fromUtc && alert.CreatedAtUtc < toUtc
             && (severity == null || alert.Severity == severity)
         orderby alert.CreatedAtUtc, alert.Id
         select new StoreAlertRecord(alert, area.Name, equipment.Name)).ToListAsync(ct);
    public async Task<long> LatestSequence(string storeId, CancellationToken ct) =>
        await context.AlertSequences.AsNoTracking().Where(s => s.StoreId == storeId).Select(s => (long?)s.LastSequence)
            .SingleOrDefaultAsync(ct) ?? 0;
    public Task<List<Alert>> ChangesSince(StoreAlertScope scope, long afterSequence, long upToSequence, int take, CancellationToken ct) =>
        Scoped(scope.Actor, scope.StoreId, null, scope.EquipmentId)
            .Where(a => a.Sequence > afterSequence && a.Sequence <= upToSequence)
            .OrderBy(a => a.Sequence).Take(take).ToListAsync(ct);
    public void AddReport(ManualReportRecord report) => context.Set<ManualReportRecord>().Add(report);
    public Task<ManualReportRecord?> ReportByClientKey(string storeId, string submittedByUserId, string clientRequestKey, CancellationToken ct) =>
        context.Set<ManualReportRecord>().AsNoTracking().SingleOrDefaultAsync(r => r.StoreId == storeId && r.SubmittedByUserId == submittedByUserId
            && r.ClientRequestKey == clientRequestKey, ct);
    public void DiscardPendingChanges() => context.ChangeTracker.Clear();
    public Task Save(CancellationToken ct) => context.SaveChangesAsync(ct);
}

public sealed class ReportPhotoRepository(ElectroLinkDbContext context) : IReportPhotoRepository
{
    public Task<ManualReportRecord?> Report(string storeId, string reportId, CancellationToken ct) =>
        context.Set<ManualReportRecord>().AsNoTracking().SingleOrDefaultAsync(r => r.Id == reportId && r.StoreId == storeId, ct);
    public Task<int> PhotoCount(string reportId, CancellationToken ct) =>
        context.Set<ReportPhoto>().CountAsync(p => p.ReportId == reportId, ct);
    public Task<ReportPhoto?> PhotoByProviderId(string reportId, string providerId, CancellationToken ct) =>
        context.Set<ReportPhoto>().AsNoTracking().SingleOrDefaultAsync(p => p.ReportId == reportId && p.ProviderId == providerId, ct);
    public Task<ReportPhotoUpload?> Upload(string providerId, CancellationToken ct) =>
        context.Set<ReportPhotoUpload>().SingleOrDefaultAsync(u => u.ProviderId == providerId, ct);
    public Task<int> SignaturesIssuedSince(string reportId, DateTime sinceUtc, CancellationToken ct) =>
        context.Set<ReportPhotoUpload>().CountAsync(u => u.ReportId == reportId && u.IssuedAtUtc >= sinceUtc, ct);
    public void Add(ReportPhoto photo) => context.Set<ReportPhoto>().Add(photo);
    public void Add(ReportPhotoUpload upload) => context.Set<ReportPhotoUpload>().Add(upload);

    public async Task<T> WithReportLock<T>(string reportId, Func<Task<T>> work, CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM alert_management.manual_reports WHERE \"Id\" = {reportId} FOR UPDATE", ct);
        var result = await work();
        await transaction.CommitAsync(ct);
        return result;
    }

    public Task<List<ReportPhotoUpload>> UnregisteredUploads(DateTime issuedBeforeUtc, int take, CancellationToken ct) =>
        context.Set<ReportPhotoUpload>().Where(u => u.RegisteredAtUtc == null && u.IssuedAtUtc < issuedBeforeUtc)
            .OrderBy(u => u.IssuedAtUtc).Take(take).ToListAsync(ct);
    public Task<List<ReportPhoto>> PhotosResolvedBefore(DateTime resolvedBeforeUtc, int take, CancellationToken ct) =>
        (from photo in context.Set<ReportPhoto>()
         join alert in context.Alerts on photo.AlertId equals alert.Id
         where alert.Status == AlertStatus.Resolved && alert.ResolvedAtUtc < resolvedBeforeUtc
         orderby photo.UploadedAtUtc
         select photo).Take(take).ToListAsync(ct);
    public void Remove(ReportPhoto photo) => context.Set<ReportPhoto>().Remove(photo);
    public void Remove(ReportPhotoUpload upload) => context.Set<ReportPhotoUpload>().Remove(upload);
    public Task Save(CancellationToken ct) => context.SaveChangesAsync(ct);
}
