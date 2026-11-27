using Hampcoders.Electrolink.API.EnergyMaintenance.Application;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.Jobs;

/// <summary>Runs <see cref="EnergyEvaluationService"/> periodically (EnergyMaintenance:Evaluation:IntervalMinutes, 60 by default).</summary>
public sealed class EnergyEvaluationJob(IServiceScopeFactory scopes, IOptions<EnergyEvaluationSettings> settings, ILogger<EnergyEvaluationJob> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Clamp(settings.Value.IntervalMinutes, 5, 1440)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var emitted = await scope.ServiceProvider.GetRequiredService<EnergyEvaluationService>().EvaluateAll(DateTime.UtcNow, stoppingToken);
                if (emitted > 0) logger.LogInformation("[Evaluation] {Count} automation events queued", emitted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "[Evaluation] Cycle failed");
            }
        }
    }
}
