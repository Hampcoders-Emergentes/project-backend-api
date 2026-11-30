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
    public static IServiceCollection AddEnergyMaintenance(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton<IUtilityRateProvider, ConfigurationUtilityRateProvider>();
        services.AddScoped<IEnergyMeasurementPort, ElectricalMonitoringMeasurementAdapter>();
        services.AddScoped<IEnergyPlanningRepository, EnergyPlanningRepository>();
        services.AddScoped<EnergyPlanningCommandService>();
        services.AddScoped<EnergyPlanningQueryService>();
        services.AddScoped<IMaintenanceCertificateRepository, MaintenanceCertificateRepository>();
        services.AddScoped<ICertificateDocumentStore, Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.Persistence.CertificateDocumentStore>();
        services.AddScoped<MaintenanceCertificateService>();
        services.AddScoped<CertificateExpiryNotifier>();
        services.AddScoped<IMaintenanceCertificateFacade, MaintenanceCertificateFacade>();
        services.AddHostedService<CertificateExpiryNotificationJob>();
        services.AddScoped<Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model.ITechnicianRepository, TechnicianRepository>();
        services.AddScoped<TechnicianDirectoryService>();
        services.Configure<EnergyEvaluationSettings>(configuration.GetSection("EnergyMaintenance:Evaluation"));
        services.AddScoped<Hampcoders.Electrolink.API.EnergyMaintenance.Domain.Model.IEvaluationNoticeRepository, EvaluationNoticeRepository>();
        services.AddScoped<EnergyEvaluationService>();
        services.AddHostedService<EnergyEvaluationJob>();
        services.AddScoped<ITechnicianDirectoryFacade, TechnicianDirectoryFacade>();
        return services;
    }
}
