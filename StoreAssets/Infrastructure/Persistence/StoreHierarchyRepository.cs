using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.StoreAssets.Infrastructure.Persistence;

public sealed class StoreHierarchyRepository(ElectroLinkDbContext context) : IStoreHierarchyRepository
{
    private IQueryable<Store> Stores(UserId actor) => context.Stores.AsNoTracking().Where(s => s.OwnerUserId == actor);
    private IQueryable<StoreArea> Areas(UserId actor, string storeId) =>
        from a in context.Areas.AsNoTracking()
        join s in Stores(actor) on a.StoreId equals s.Id
        where s.Id == storeId
        select a;
    private IQueryable<ElectricalEquipment> Equipment(UserId actor, string storeId, string areaId) =>
        from e in context.Equipment.AsNoTracking()
        join a in Areas(actor, storeId) on e.AreaId equals a.Id
        where a.Id == areaId
        select e;

    public Task<Store?> FindStoreAsync(UserId actor, string storeId, CancellationToken ct) =>
        Stores(actor).SingleOrDefaultAsync(s => s.Id == storeId, ct);
    public Task<StoreArea?> FindAreaAsync(UserId actor, string storeId, string areaId, CancellationToken ct) =>
        Areas(actor, storeId).SingleOrDefaultAsync(a => a.Id == areaId, ct);
    public Task<ElectricalEquipment?> FindEquipmentAsync(UserId actor, string storeId, string areaId, string equipmentId, CancellationToken ct) =>
        Equipment(actor, storeId, areaId).SingleOrDefaultAsync(e => e.Id == equipmentId, ct);
    public Task<ElectricalEquipment?> FindEquipmentInStoreAsync(UserId actor, string storeId, string equipmentId, CancellationToken ct) =>
        (from e in context.Equipment.AsNoTracking()
         join a in Areas(actor, storeId) on e.AreaId equals a.Id
         where e.Id == equipmentId
         select e).SingleOrDefaultAsync(ct);
    public Task<List<Store>> ListStoresAsync(UserId actor, int skip, int take, CancellationToken ct) =>
        Stores(actor).OrderBy(s => s.Id).Skip(skip).Take(take).ToListAsync(ct);
    public Task<int> CountStoresAsync(UserId actor, CancellationToken ct) => Stores(actor).CountAsync(ct);
    public Task<List<StoreArea>> ListAreasAsync(UserId actor, string storeId, int skip, int take, CancellationToken ct) =>
        Areas(actor, storeId).OrderBy(a => a.Id).Skip(skip).Take(take).ToListAsync(ct);
    public Task<List<ElectricalEquipment>> ListEquipmentAsync(UserId actor, string storeId, string areaId, int skip, int take, CancellationToken ct) =>
        Equipment(actor, storeId, areaId).OrderBy(e => e.Id).Skip(skip).Take(take).ToListAsync(ct);
    public Task<string?> StoreNameAsync(string storeId, CancellationToken ct) =>
        context.Stores.AsNoTracking().Where(s => s.Id == storeId).Select(s => (string?)s.Name).SingleOrDefaultAsync(ct);
    public async Task<UserId?> StoreOwnerAsync(string storeId, CancellationToken ct) =>
        (await context.Stores.AsNoTracking().Where(s => s.Id == storeId).Select(s => new { s.OwnerUserId }).SingleOrDefaultAsync(ct))?.OwnerUserId;
    public Task<int> CountEquipmentInStoreAsync(string storeId, CancellationToken ct) =>
        (from e in context.Equipment join a in context.Areas on e.AreaId equals a.Id where a.StoreId == storeId select e.Id).CountAsync(ct);
    public Task<List<Store>> ListAllStoresAsync(int skip, int take, CancellationToken ct) =>
        context.Stores.AsNoTracking().OrderBy(s => s.Id).Skip(skip).Take(take).ToListAsync(ct);
    public void Add(Store store) => context.Stores.Add(store);
    public void Add(StoreArea area) => context.Areas.Add(area);
    public void Add(ElectricalEquipment equipment) => context.Equipment.Add(equipment);
    public void Update(ElectricalEquipment equipment) => context.Equipment.Update(equipment);
    public void Update(Store store) => context.Stores.Update(store);
    public void Update(StoreArea area) => context.Areas.Update(area);
    public Task<int> CountAreasAsync(string storeId, CancellationToken ct) => context.Areas.CountAsync(a => a.StoreId == storeId, ct);
    public Task<int> CountEquipmentInAreaAsync(string areaId, CancellationToken ct) => context.Equipment.CountAsync(e => e.AreaId == areaId, ct);
    public async Task SaveAsync(CancellationToken ct) => await context.SaveChangesAsync(ct);
}
