using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using System.Globalization;
using Hampcoders.Electrolink.API.AlertManagement.Interfaces.ACL;
using Hampcoders.Electrolink.API.Notifications.Application;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Dispatch;

/// <summary>Delivers queued external alert dispatches with retries and backoff; failures end as FAILED rows.</summary>
public sealed class AlertDispatchWorker(IServiceScopeFactory scopes, ILogger<AlertDispatchWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);
    private const int BatchSize = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try { await DeliverDue(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "[Alerts] Dispatch cycle failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task DeliverDue(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var dispatches = scope.ServiceProvider.GetRequiredService<IAlertDispatchRepository>();
        var alerts = scope.ServiceProvider.GetRequiredService<IAlertDescriptionFacade>();
        var channels = scope.ServiceProvider.GetServices<IExternalAlertChannel>().ToDictionary(c => c.Channel);
        var routes = scope.ServiceProvider.GetRequiredService<Notifications.Domain.Repositories.IStoreNotificationPreferenceRepository>();
        var due = await dispatches.Due(DateTime.UtcNow, BatchSize, ct);
        foreach (var dispatch in due)
        {
            try
            {
                if (!channels.TryGetValue(dispatch.Channel, out var channel))
                    throw new InvalidOperationException($"No adapter for channel {dispatch.Channel}.");
                var description = await alerts.Describe(dispatch.AlertId, ct) ?? throw new InvalidOperationException("Alert not found.");
                var message = Compose(description);
                var recipient = await RecipientOf(routes, dispatch, ct);
                await channel.DeliverAsync(dispatch.Destination, message with
                {
                    Details = message.Details! with { StoreId = dispatch.StoreId },
                    Context = new DispatchContext(dispatch.Id, dispatch.StoreId, dispatch.AlertId, recipient)
                }, ct);
                if (channel.IsConfigured) dispatch.MarkSent(DateTime.UtcNow);
                else
                {
                    // Log-only adapter: record it honestly and let the next channel of the chain try.
                    dispatch.MarkSkippedUnconfigured(DateTime.UtcNow);
                    logger.LogWarning("[Alerts] Dispatch {DispatchId}: {Channel} has no provider configured; skipped", dispatch.Id, dispatch.Channel);
                    await FallBack(dispatches, dispatch, ct);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                dispatch.MarkAttemptFailed(ex.Message, DateTime.UtcNow);
                logger.LogWarning(ex, "[Alerts] Dispatch {DispatchId} attempt {Attempt} failed", dispatch.Id, dispatch.Attempts);
                if (dispatch.ShouldFallBack) await FallBack(dispatches, dispatch, ct);
            }
            await dispatches.Save(ct);
        }
    }

    /// <summary>Name and role of the stored route a dispatch was staged from (null fields for critical escalation targets).</summary>
    private static async Task<NotificationRecipient> RecipientOf(Notifications.Domain.Repositories.IStoreNotificationPreferenceRepository routes,
        AlertDispatch dispatch, CancellationToken ct)
    {
        var route = (await routes.ListByStore(dispatch.StoreId, ct)).FirstOrDefault(r => r.Channel == dispatch.Channel
            && string.Equals(r.Destination, dispatch.Destination, StringComparison.OrdinalIgnoreCase));
        var isEmail = dispatch.Channel == "EMAIL";
        return new NotificationRecipient(null, route?.RecipientName, route?.RecipientRole,
            isEmail ? dispatch.Destination : null, isEmail ? null : dispatch.Destination);
    }

    /// <summary>
    ///     The channel failed, so the next standby tier of the alert is activated and the reroute is
    ///     logged (and stored on the activated dispatches). Tiers are activated once; a delivered tier stops the chain.
    /// </summary>
    private async Task FallBack(IAlertDispatchRepository dispatches, AlertDispatch failed, CancellationToken ct)
    {
        var all = await dispatches.OfAlert(failed.AlertId, ct);
        if (all.Any(d => d.Tier == failed.Tier && d.Status == AlertDispatch.Sent)) return;
        // A later tier is already active: this failure was handled by an earlier reroute.
        if (all.Any(d => d.Tier > failed.Tier && d.Status != AlertDispatch.Standby)) return;
        var next = all.Where(d => d.Status == AlertDispatch.Standby).OrderBy(d => d.Tier).ToList();
        if (next.Count == 0)
        {
            logger.LogError("[Alerts] Alert {AlertId}: {Channel} failed and no fallback channel is configured", failed.AlertId, failed.Channel);
            return;
        }
        var tier = next[0].Tier;
        var reason = $"{failed.Channel} failed (attempt {failed.Attempts}): {failed.LastError}";
        foreach (var d in next.Where(d => d.Tier == tier)) d.Activate(reason, DateTime.UtcNow);
        logger.LogWarning("[Alerts] Alert {AlertId} rerouted from {From} to {To}: {Reason}", failed.AlertId, failed.Channel,
            string.Join(",", next.Where(d => d.Tier == tier).Select(d => d.Channel).Distinct()), reason);
    }

    private static ExternalAlertMessage Compose(AlertSummary a)
    {
        var label = a.IsCriticalLeakage ? "CRITICAL CURRENT LEAKAGE" : $"{a.Severity} {a.AnomalyType}";
        if (a.Description != null) label += $" ({a.ReportCategory}: {a.Description})";
        var subject = $"[Electrolink] {label} - {a.EquipmentName} ({a.StoreName})";
        var lines = new List<string>
        {
            label, $"Store: {a.StoreName}", $"Area: {a.AreaName}", $"Equipment: {a.EquipmentName}",
            "Detected at: " + a.CapturedAtUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC",
            $"Alert: {a.AlertId}", ""
        };
        if (a.IsCriticalLeakage) lines.Add("Disconnect the equipment and keep people away until it is inspected.");
        lines.Add("Open the Electrolink dashboard to acknowledge this alert.");
        var body = string.Join('\n', lines);
        return new(subject, body, new ExternalAlertDetails(a.AlertId, "", a.StoreName, a.AreaName, a.EquipmentId, a.EquipmentName, a.AnomalyType,
            a.Severity, a.IsCriticalLeakage, a.CapturedAtUtc));
    }
}
