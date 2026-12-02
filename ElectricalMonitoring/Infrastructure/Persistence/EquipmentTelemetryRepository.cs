using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;
namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Persistence;

public sealed class EquipmentTelemetryRepository(ElectroLinkDbContext context) : IEquipmentTelemetryRepository
{
    // Only the active binding counts for ingestion and the live views; unbound rows remain for history joins.
    public Task<EquipmentDeviceBinding?> ByEquipment(string id, CancellationToken ct) =>
        context.DeviceBindings.AsNoTracking().SingleOrDefaultAsync(b => b.EquipmentId == id && b.UnlinkedAtUtc == null, ct);
    public Task<EquipmentDeviceBinding?> ByDevice(string id, CancellationToken ct) =>
        context.DeviceBindings.AsNoTracking().SingleOrDefaultAsync(b => b.DeviceId == id && b.UnlinkedAtUtc == null, ct);
    public Task<EquipmentDeviceBinding?> TrackActiveByEquipment(string id, CancellationToken ct) =>
        context.DeviceBindings.SingleOrDefaultAsync(b => b.EquipmentId == id && b.UnlinkedAtUtc == null, ct);
    public async Task<ThresholdConfig> ThresholdsOf(string equipmentId, CancellationToken ct) =>
        (await context.Equipment.AsNoTracking().SingleOrDefaultAsync(e => e.Id == equipmentId, ct) ?? throw new HierarchyNotFoundException()).Thresholds;
    public async Task<bool> UsesDefaultThresholds(string equipmentId, CancellationToken ct) =>
        await context.Equipment.AsNoTracking().Where(e => e.Id == equipmentId).Select(e => e.ThresholdsCustomizedAtUtc == null)
            .SingleOrDefaultAsync(ct);
    public async Task<List<BindingSilenceRow>> ActiveBindingSilence(CancellationToken ct)
    {
        var rows = await (from b in context.DeviceBindings.AsNoTracking()
                          join e in context.Equipment.AsNoTracking() on b.EquipmentId equals e.Id
                          where b.UnlinkedAtUtc == null
                          select new
                          {
                              b.Id, b.EquipmentId, b.OwnerUserId, b.LinkedAtUtc, e.Thresholds.DisconnectionThresholdMin,
                              Default = e.ThresholdsCustomizedAtUtc == null,
                              Last = context.Measurements.Where(m => m.BindingId == b.Id).Max(m => (DateTime?)m.CapturedAtUtc)
                          }).ToListAsync(ct);
        return rows.Select(r => new BindingSilenceRow(r.Id, r.EquipmentId, r.OwnerUserId, r.LinkedAtUtc, r.Last,
            r.DisconnectionThresholdMin, r.Default)).ToList();
    }
    public Task<EquipmentMeasurement?> FindReading(string bindingId, string readingId, CancellationToken ct) =>
        context.Measurements.AsNoTracking().SingleOrDefaultAsync(r => r.BindingId == bindingId && r.ReadingId == readingId, ct);
    public Task<List<EquipmentMeasurement>> Recent(string bindingId, CancellationToken ct) => context.Measurements.AsNoTracking()
        .Where(r => r.BindingId == bindingId).OrderByDescending(r => r.CapturedAtUtc).ThenByDescending(r => r.ReadingId).Take(120).ToListAsync(ct);
    public async Task<(List<EquipmentMeasurement> Rows, int Total)> History(Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects.UserId actor,
        string storeId, string areaId, string equipmentId, DateTime fromUtc, DateTime toUtc, int skip, int take, CancellationToken ct)
    {
        var query = from reading in context.Measurements.AsNoTracking()
         join binding in context.DeviceBindings.AsNoTracking() on reading.BindingId equals binding.Id
         join equipment in context.Equipment.AsNoTracking() on binding.EquipmentId equals equipment.Id
         join area in context.Areas.AsNoTracking() on equipment.AreaId equals area.Id
         join store in context.Stores.AsNoTracking() on area.StoreId equals store.Id
         where store.OwnerUserId == actor && binding.OwnerUserId == actor && store.Id == storeId
             && area.Id == areaId && equipment.Id == equipmentId
             && reading.CapturedAtUtc >= fromUtc && reading.CapturedAtUtc < toUtc
         select reading;
        var total = await query.CountAsync(ct);
        var rows = total <= skip ? [] : await query.OrderBy(r => r.CapturedAtUtc).ThenBy(r => EF.Functions.Collate(r.ReadingId, "C"))
            .Skip(skip).Take(take).ToListAsync(ct);
        return (rows, total);
    }
    public Task<List<SeriesBucketRow>> Series(UserId actor, string equipmentId, DateTime fromUtc, DateTime toUtc, int bucketSeconds,
        CancellationToken ct) => SeriesQuery(actor, equipmentId, fromUtc, toUtc, bucketSeconds).ToListAsync(ct);
    /// <summary>
    ///     One grouped query. The service has already authorized the store/area/equipment chain; this keeps the binding-owner
    ///     check and lets PostgreSQL use the (BindingId, CapturedAtUtc) index with a semi-join instead of a five-table join.
    /// </summary>
    public IQueryable<SeriesBucketRow> SeriesQuery(UserId actor, string equipmentId, DateTime fromUtc, DateTime toUtc, int bucketSeconds)
    {
        var bindingIds = context.DeviceBindings.AsNoTracking()
            .Where(b => b.EquipmentId == equipmentId && b.OwnerUserId == actor).Select(b => b.Id);
        return context.Measurements.AsNoTracking()
            .Where(r => bindingIds.Contains(r.BindingId) && r.CapturedAtUtc >= fromUtc && r.CapturedAtUtc < toUtc)
            .GroupBy(r => Math.Floor((r.CapturedAtUtc - fromUtc).TotalSeconds / bucketSeconds))
            .OrderBy(g => g.Key)
            .Select(g => new SeriesBucketRow((long)g.Key, g.Count(), g.Max(r => r.CapturedAtUtc),
                g.Count(r => r.AnomalyType != null), g.Max(r => r.AnomalyType),
                g.Average(r => r.Voltage), g.Min(r => r.Voltage), g.Max(r => r.Voltage),
                g.Average(r => r.Current), g.Min(r => r.Current), g.Max(r => r.Current),
                g.Average(r => r.PowerFactor), g.Min(r => r.PowerFactor), g.Max(r => r.PowerFactor),
                g.Average(r => r.Frequency), g.Min(r => r.Frequency), g.Max(r => r.Frequency),
                g.Average(r => r.TemperatureCelsius), g.Min(r => r.TemperatureCelsius), g.Max(r => r.TemperatureCelsius)));
    }
    public Task<List<PowerSampleRow>> PowerSamples(Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects.UserId actor, string storeId,
        DateTime fromUtc, DateTime toUtc, CancellationToken ct, string? equipmentId = null) =>
        (from reading in context.Measurements.AsNoTracking()
         join binding in context.DeviceBindings.AsNoTracking() on reading.BindingId equals binding.Id
         join equipment in context.Equipment.AsNoTracking() on binding.EquipmentId equals equipment.Id
         join area in context.Areas.AsNoTracking() on equipment.AreaId equals area.Id
         join store in context.Stores.AsNoTracking() on area.StoreId equals store.Id
         where store.Id == storeId && store.OwnerUserId == actor && reading.CapturedAtUtc >= fromUtc && reading.CapturedAtUtc < toUtc
             && (equipmentId == null || equipment.Id == equipmentId)
         orderby equipment.Id, reading.CapturedAtUtc
         select new PowerSampleRow(equipment.Id, reading.CapturedAtUtc, reading.Voltage, reading.Current, reading.PowerFactor)).ToListAsync(ct);
    public Task<List<EquipmentMeasurement>> FindReadings(string bindingId, IReadOnlyCollection<string> readingIds, CancellationToken ct) =>
        context.Measurements.AsNoTracking().Where(r => r.BindingId == bindingId && readingIds.Contains(r.ReadingId)).ToListAsync(ct);
    public Task MarkStoresSynchronized(IReadOnlyCollection<string> equipmentIds, DateTime atUtc, CancellationToken ct)
    {
        var storeIds = from e in context.Equipment join a in context.Areas on e.AreaId equals a.Id
                       where equipmentIds.Contains(e.Id) select a.StoreId;
        // Monotonic: a slow, older batch never moves the marker backwards.
        return context.Stores.Where(s => storeIds.Contains(s.Id) && (s.LastEdgeSyncAtUtc == null || s.LastEdgeSyncAtUtc < atUtc))
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.LastEdgeSyncAtUtc, (DateTime?)atUtc), ct);
    }
    public void Add(EquipmentDeviceBinding binding) => context.DeviceBindings.Add(binding);
    public void Add(EquipmentMeasurement reading) => context.Measurements.Add(reading);
    public async Task Save(CancellationToken ct)
    {
        try { await context.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { throw new EquipmentConflictException(); }
    }
}
