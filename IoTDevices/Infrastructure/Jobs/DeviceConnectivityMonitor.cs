using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.IoTDevices.Application;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.IoTDevices.Infrastructure.Jobs;

/// <summary>Runs <see cref="DeviceConnectivitySweep"/> on a fixed interval (default every 10 s).</summary>
public sealed class DeviceConnectivityMonitor(IServiceScopeFactory scopes, IOptions<IoTDeviceSettings> settings,
    ILogger<DeviceConnectivityMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Clamp(settings.Value.SweepIntervalSeconds, 1, 300));
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<DeviceConnectivitySweep>().Run(DateTime.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // e.g. database unavailable: keep the host alive and try again on the next tick.
                logger.LogError(ex, "[IoT] Device connectivity sweep failed");
            }
        } while (await WaitNext(timer, stoppingToken));
    }

    private static async Task<bool> WaitNext(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }
}
