using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.AlertManagement.Infrastructure.Realtime;
using Hampcoders.Electrolink.API.AlertManagement.Infrastructure.Storage;
using Hampcoders.Electrolink.API.Shared.Infrastructure.ExternalProviders;
using Hampcoders.Electrolink.API.AlertManagement.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.AlertManagement.Infrastructure.Configuration;

public static class AlertManagementServiceCollectionExtensions
{
    /// <summary>Alert Management: alert lifecycle, staff reports, shift attribution and the public alert ACLs.</summary>
    public static IServiceCollection AddAlertManagement(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ReportPhotoSettings>(configuration.GetSection(ReportPhotoSettings.SectionName));
        // Report photos share the Cloudinary account of profile photos; with file storage disabled the photo endpoints answer 503.
        if (string.Equals(configuration["ExternalProviders:FileStorage"] ?? "cloudinary", "cloudinary", StringComparison.OrdinalIgnoreCase))
        {
            services.Configure<CloudinarySettings>(configuration.GetSection(CloudinarySettings.SectionName));
            services.AddSingleton<IReportPhotoStorage, CloudinaryReportPhotoStorage>();
        }
        else services.AddSingleton<IReportPhotoStorage, DisabledReportPhotoStorage>();
        services.AddScoped<IReportPhotoRepository, ReportPhotoRepository>();
        services.AddScoped<ReportPhotoService>();
        services.AddScoped<ReportPhotoMaintenance>();
        services.AddHostedService<ReportPhotoMaintenanceJob>();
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
