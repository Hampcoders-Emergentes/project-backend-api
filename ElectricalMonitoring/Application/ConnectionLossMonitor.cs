using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.AlertManagement.Interfaces.ACL;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Repositories;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Application;

/// <summary>Bound from "Alerts:ConnectionLoss".</summary>
public sealed class ConnectionLossSettings
{
    /// <summary>Runs the background sweep. Tests and one-off tools can disable it and call <see cref="ConnectionLossMonitor.Run"/>.</summary>
    public bool Enabled { get; set; } = true;
    public int SweepSeconds { get; set; } = 60;
}

/// <summary>
///     Raises a CONNECTION_LOST alert (non-critical) for every bound sensor that has not reported a reading for longer than its
///     equipment's disconnection window (a sensor that never reported counts from when it was bound). One silence episode
///     opens one alert, and an equipment that already has an active CONNECTION_LOST alert gets no other one, so the sweep can
///     run every minute without paging anyone twice.
/// </summary>
public sealed class ConnectionLossMonitor(IEquipmentTelemetryRepository repository, IAlertIntakeFacade alerts,
    ILogger<ConnectionLossMonitor> logger)
{
    public async Task<int> Run(DateTime nowUtc, CancellationToken ct)
    {
        var raised = 0;
        foreach (var row in await repository.ActiveBindingSilence(ct))
        {
            var silentSince = row.LastCapturedAtUtc ?? row.LinkedAtUtc;
            if (nowUtc - silentSince <= TimeSpan.FromMinutes(row.DisconnectionThresholdMin)) continue;
            var key = $"connection-lost:{row.BindingId}:{silentSince.Ticks}";
            if (await alerts.StageRule(new RuleAnomaly(key, row.EquipmentId, row.OwnerUserId, AnomalyTypes.ConnectionLost,
                    nameof(EAnomalySeverity.Medium), nowUtc, row.UsesDefaultThresholds, FoldIntoActive: false), ct))
            {
                raised++;
                logger.LogWarning("[Telemetry] Equipment {EquipmentId}: no reading since {Since:O}; CONNECTION_LOST raised", row.EquipmentId, silentSince);
            }
        }
        await repository.Save(ct);
        await alerts.PublishCommitted(ct);
        return raised;
    }
}

/// <summary>Runs <see cref="ConnectionLossMonitor"/> every Alerts:ConnectionLoss:SweepSeconds (60 s by default).</summary>
public sealed class ConnectionLossJob(IServiceScopeFactory scopes, IOptions<ConnectionLossSettings> settings, ILogger<ConnectionLossJob> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Value.Enabled) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(settings.Value.SweepSeconds, 10, 3600)));
        while (await Next(timer, stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ConnectionLossMonitor>().Run(DateTime.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "[Telemetry] Connection-loss sweep failed"); }
        }
    }

    private static async Task<bool> Next(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }
}
