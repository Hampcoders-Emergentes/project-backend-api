using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.StoreAssets.Domain.Repositories;

public interface IStoreHierarchyRepository
{
    Task<Store?> FindStoreAsync(UserId actor, string storeId, CancellationToken ct);
    Task<StoreArea?> FindAreaAsync(UserId actor, string storeId, string areaId, CancellationToken ct);
    Task<ElectricalEquipment?> FindEquipmentAsync(UserId actor, string storeId, string areaId, string equipmentId, CancellationToken ct);
    Task<ElectricalEquipment?> FindEquipmentInStoreAsync(UserId actor, string storeId, string equipmentId, CancellationToken ct);
    Task<List<Store>> ListStoresAsync(UserId actor, int skip, int take, CancellationToken ct);
    Task<int> CountStoresAsync(UserId actor, CancellationToken ct);
    Task<List<StoreArea>> ListAreasAsync(UserId actor, string storeId, int skip, int take, CancellationToken ct);
    Task<List<ElectricalEquipment>> ListEquipmentAsync(UserId actor, string storeId, string areaId, int skip, int take, CancellationToken ct);
    /// <summary>Name of the store without ownership check (internal jobs).</summary>
    Task<string?> StoreNameAsync(string storeId, CancellationToken ct);
    Task<UserId?> StoreOwnerAsync(string storeId, CancellationToken ct);
    Task<int> CountEquipmentInStoreAsync(string storeId, CancellationToken ct);
    Task<List<Store>> ListAllStoresAsync(int skip, int take, CancellationToken ct);
    void Add(Store store);
    void Add(StoreArea area);
    void Add(ElectricalEquipment equipment);
    void Update(ElectricalEquipment equipment);
    void Update(Store store);
    void Update(StoreArea area);
    /// <summary>Areas of the store that are not deleted.</summary>
    Task<int> CountAreasAsync(string storeId, CancellationToken ct);
    /// <summary>Equipment of the area that is not deleted.</summary>
    Task<int> CountEquipmentInAreaAsync(string areaId, CancellationToken ct);
    Task SaveAsync(CancellationToken ct);
}
