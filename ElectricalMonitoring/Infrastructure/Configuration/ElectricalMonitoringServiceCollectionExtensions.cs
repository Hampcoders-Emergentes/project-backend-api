using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Repositories;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Persistence;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Realtime;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Services;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Configuration;

public static class ElectricalMonitoringServiceCollectionExtensions
{
    /// <summary>Electrical Monitoring: telemetry ingestion, deterministic evaluation, risk, grid status and dashboards.</summary>
    public static IServiceCollection AddElectricalMonitoring(this IServiceCollection services)
    {
        services.AddScoped<IEquipmentTelemetryRepository, EquipmentTelemetryRepository>();
        services.AddScoped<IDeviceLinkAuthority, DeviceRegistryLinkAuthority>();
        services.AddScoped<ITelemetryBroadcastPort, RealtimeTelemetryAdapter>();
        services.AddScoped<EquipmentTelemetryService>();
        services.AddScoped<IStoreDashboardReadRepository, StoreDashboardReadRepository>();
        services.AddScoped<IStoreAlertSummaryPort, StoreAlertSummaryAdapter>();
        services.AddScoped<StoreDashboardService>();
        services.AddScoped<StoreOperationsService>();
        services.AddScoped<IStoreMeasurementFacade, StoreMeasurementFacade>();
        services.AddScoped<IEquipmentLiveStatusFacade, EquipmentLiveStatusFacade>();
        services.AddOptions<ConnectionLossSettings>().BindConfiguration("Alerts:ConnectionLoss");
        services.AddScoped<ConnectionLossMonitor>();
        services.AddHostedService<ConnectionLossJob>();
        return services;
    }
}
