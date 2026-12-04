using Hampcoders.Electrolink.API.Analytics.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Analytics.Application.Internal.QueryServices;
using Hampcoders.Electrolink.API.Analytics.Domain.Repositories;
using Hampcoders.Electrolink.API.Analytics.Infrastructure.ACL;
using Hampcoders.Electrolink.API.Analytics.Infrastructure.Persistence.EFC.Compliance;
using Hampcoders.Electrolink.API.Analytics.Infrastructure.Persistence.EFC.Reports;
using Hampcoders.Electrolink.API.Analytics.Infrastructure.Reporting;
using Hampcoders.Electrolink.API.Shared.Domain.Energy;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Energy;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hampcoders.Electrolink.API.Analytics.Infrastructure.Interfaces.ASP.Configuration.Extensions;

public static class WebApplicationBuilderExtensions
{
    public static void AddAnalyticsContextServices(this WebApplicationBuilder builder)
    {
        // Store consumption analytics (ports and adapters)
        builder.Services.AddScoped<IStoreMeasurementPort, ElectricalMonitoringMeasurementAdapter>();
        builder.Services.AddSingleton<IConsumptionReportExporter, CsvConsumptionReportExporter>();
        builder.Services.AddScoped<StoreConsumptionQueryService>();

        // Energy cost, forecasting, period comparison and efficiency reports
        builder.Services.TryAddSingleton<IUtilityRateProvider, ConfigurationUtilityRateProvider>();
        builder.Services.AddSingleton<IEnergyReportRenderer, EnergyReportRenderer>();
        builder.Services.AddScoped<IEnergyReportStorage, DbEnergyReportStorage>();
        builder.Services.AddScoped<EnergyCostQueryService>();
        builder.Services.AddScoped<EnergyReportCommandService>();
        builder.Services.AddScoped<EnergyInsightsQueryService>();

        // Compliance analytics: weekly checklists, score and the signed OHS dossier
        builder.Services.AddScoped<IComplianceRecordsRepository, ComplianceRecordsRepository>();
        builder.Services.AddScoped<ComplianceStoreProfiles>();
        builder.Services.AddScoped<IComplianceAlertPort, AlertManagementComplianceAdapter>();
        builder.Services.AddScoped<ICertificateStatusPort, CertificateStatusAdapter>();
        builder.Services.AddScoped<ISensorCoveragePort, SensorCoverageAdapter>();
        builder.Services.AddScoped<IComplianceSignaturePort, ComplianceSignatureAdapter>();
        builder.Services.AddSingleton<IOhsReportGenerator, OhsReportPdfGenerator>();
        builder.Services.AddScoped<SafetyChecklistService>();
        builder.Services.AddScoped<ChecklistInspectorService>();
        builder.Services.AddScoped<ComplianceAssessmentService>();

        // Queued (asynchronous) energy and OHS report generation
        builder.Services.AddSingleton<ReportJobSignal>();
        builder.Services.AddScoped<IReportJobRepository, ReportJobRepository>();
        builder.Services.AddScoped<ReportJobService>();
        builder.Services.AddScoped<ReportJobProcessor>();
        builder.Services.AddHostedService<ReportJobWorker>();
    }
}
