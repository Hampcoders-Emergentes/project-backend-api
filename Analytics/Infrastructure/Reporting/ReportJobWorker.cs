using Hampcoders.Electrolink.API.Analytics.Application.Internal.CommandServices;

namespace Hampcoders.Electrolink.API.Analytics.Infrastructure.Reporting;

/// <summary>
///     Generates queued reports one at a time. Woken when a job is queued and every Reports:Queue:PollSeconds (default 5)
///     for retries. Disabled with Reports:Queue:Enabled=false (jobs then stay QUEUED).
/// </summary>
public sealed class ReportJobWorker(IServiceScopeFactory scopes, ReportJobSignal signal, IConfiguration configuration,
    ILogger<ReportJobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Reports:Queue:Enabled", true)) return;
        var poll = TimeSpan.FromSeconds(Math.Clamp(configuration.GetValue("Reports:Queue:PollSeconds", 5), 1, 300));
        await RequeueInterrupted(stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                while (await ProcessNext(stoppingToken)) { }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "[Reports] Queue processing failed");
            }
            try { await signal.WaitAsync(poll, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task<bool> ProcessNext(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IReportJobRepository>();
        var jobId = await repository.ClaimNext(DateTime.UtcNow, ct);
        if (jobId == null) return false;
        await scope.ServiceProvider.GetRequiredService<ReportJobProcessor>().Run(jobId, ct);
        return true;
    }

    private async Task RequeueInterrupted(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var count = await scope.ServiceProvider.GetRequiredService<IReportJobRepository>().RequeueInterrupted(DateTime.UtcNow, ct);
            if (count > 0) logger.LogWarning("[Reports] {Count} interrupted report jobs were queued again", count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "[Reports] Could not requeue interrupted jobs");
        }
    }
}
