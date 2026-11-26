using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.AlertManagement.Infrastructure.Realtime;
using Hampcoders.Electrolink.API.AlertManagement.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.AlertManagement.Infrastructure.Configuration;

public static class AlertManagementServiceCollectionExtensions
{
    /// <summary>Alert Management: alert lifecycle, staff reports, shift attribution and the public alert ACLs.</summary>
    public static IServiceCollection AddAlertManagement(this IServiceCollection services)
    {
        services.AddScoped<IAlertRepository, AlertRepository>();
        services.AddScoped<AlertMaterializer>();
        services.AddScoped<AlertService>();
        services.AddScoped<IAlertIntakeFacade, AlertIntakeFacade>();
        services.AddScoped<IAlertNotificationPort, RealtimeAlertNotificationAdapter>();
        services.AddScoped<IOnDutyWorkerPort, OnDutyWorkerAdapter>();
        services.AddScoped<IStoreAlertHistoryFacade, StoreAlertHistoryFacade>();
        services.AddScoped<AlertManagementFacade>();
        services.AddScoped<IAlertDescriptionFacade>(sp => sp.GetRequiredService<AlertManagementFacade>());
        services.AddScoped<IStoreAlertSummaryFacade>(sp => sp.GetRequiredService<AlertManagementFacade>());
        return services;
    }
}
