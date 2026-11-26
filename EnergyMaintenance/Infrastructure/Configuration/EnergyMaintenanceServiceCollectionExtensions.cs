using Hampcoders.Electrolink.API.EnergyMaintenance.Application;
using Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Repositories;
using Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.ACL;
using Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.Jobs;
using Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.Persistence;
using Hampcoders.Electrolink.API.EnergyMaintenance.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Energy;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Energy;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.Configuration;

public static class EnergyMaintenanceServiceCollectionExtensions
{
    /// <summary>Energy &amp; Maintenance: opening hours, budgets, off-hours detection, predictive maintenance and certificates.</summary>
    public static IServiceCollection AddEnergyMaintenance(this IServiceCollection services)
    {
        services.TryAddSingleton<IUtilityRateProvider, ConfigurationUtilityRateProvider>();
        services.AddScoped<IEnergyMeasurementPort, ElectricalMonitoringMeasurementAdapter>();
        services.AddScoped<IEnergyPlanningRepository, EnergyPlanningRepository>();
        services.AddScoped<EnergyPlanningCommandService>();
        services.AddScoped<EnergyPlanningQueryService>();
        services.AddScoped<IMaintenanceCertificateRepository, MaintenanceCertificateRepository>();
        services.AddScoped<MaintenanceCertificateService>();
        services.AddScoped<CertificateExpiryNotifier>();
        services.AddScoped<IMaintenanceCertificateFacade, MaintenanceCertificateFacade>();
        services.AddHostedService<CertificateExpiryNotificationJob>();
        return services;
    }
}
