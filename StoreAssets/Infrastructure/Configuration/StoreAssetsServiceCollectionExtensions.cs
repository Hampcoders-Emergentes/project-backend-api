using Hampcoders.Electrolink.API.StoreAssets.Application;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Repositories;
using Hampcoders.Electrolink.API.StoreAssets.Infrastructure.Persistence;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.StoreAssets.Infrastructure.Configuration;

public static class StoreAssetsServiceCollectionExtensions
{
    /// <summary>Store &amp; Electrical Asset Management: stores, areas, equipment, thresholds, layout, safety, shifts, panel pause.</summary>
    public static IServiceCollection AddStoreAssets(this IServiceCollection services)
    {
        services.AddScoped<IStoreHierarchyRepository, StoreHierarchyRepository>();
        services.AddScoped<StoreHierarchyService>();
        services.AddScoped<IStoreAssetDependencyPort, StoreAssetDependencyAdapter>();
        services.AddScoped<StoreAssetLifecycleService>();
        services.AddScoped<EquipmentThresholdService>();
        services.AddScoped<IStoreAccessFacade, StoreAccessFacade>();
        services.AddScoped<IKitchenOperationsRepository, KitchenOperationsRepository>();
        services.AddScoped<ShiftOperationsService>();
        services.AddScoped<PanelPauseService>();
        services.AddScoped<KitchenSafetyService>();
        services.AddScoped<AreaEnvironmentService>();
        services.AddScoped<KitchenLayoutService>();
        services.AddScoped<IStaffRosterFacade, StaffRosterFacade>();
        return services;
    }
}
