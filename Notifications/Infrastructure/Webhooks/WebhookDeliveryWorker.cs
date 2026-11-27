using Hampcoders.Electrolink.API.Notifications.Domain.Model;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Webhooks;

/// <summary>Delivers due outbox rows to n8n every few seconds, with the shared retry/backoff policy; exhausted rows end FAILED.</summary>
public sealed class WebhookDeliveryWorker(IServiceScopeFactory scopes, ILogger<WebhookDeliveryWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    private const int BatchSize = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try { await DeliverDue(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "[Webhooks] Delivery cycle failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task<int> DeliverDue(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var deliveries = scope.ServiceProvider.GetRequiredService<IWebhookDeliveryRepository>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<N8nWebhookDispatcher>();
        var due = await deliveries.Due(DateTime.UtcNow, BatchSize, ct);
        foreach (var delivery in due)
        {
            try
            {
                delivery.MarkSent(await dispatcher.SendAsync(delivery, ct), DateTime.UtcNow);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                delivery.MarkAttemptFailed(ex.Message, (ex as WebhookDeliveryException)?.StatusCode, DateTime.UtcNow);
                if (delivery.Status == WebhookDelivery.Failed)
                    logger.LogError("[Webhooks] {Event} delivery {Id} dead-lettered after {Attempts} attempts: {Error}",
                        delivery.EventName, delivery.Id, delivery.Attempts, delivery.LastError);
                else
                    logger.LogWarning("[Webhooks] {Event} delivery {Id} attempt {Attempt} failed: {Error}",
                        delivery.EventName, delivery.Id, delivery.Attempts, delivery.LastError);
            }
            await deliveries.Save(ct);
        }
        return due.Count;
    }
}
