using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.Notifications.Application;

/// <summary>Alert route of a store: channel plus destination (null for the in-app feed).</summary>
public sealed record AlertRoute(string Channel, string? Destination);

/// <summary>Outbound port: effective alert routes of a store for one severity (store defaults applied).</summary>
public interface IAlertRoutingPolicyPort
{
    Task<IReadOnlyList<AlertRoute>> RoutesFor(string storeId, string severity, CancellationToken ct);
}

/// <summary>Outbound port: channel order (primary first) of the store owner's preference, or the default order.</summary>
public interface IChannelOrderPort
{
    Task<IReadOnlyList<string>> OrderFor(string storeId, CancellationToken ct);
}

/// <summary>Machine-readable alert fields for structured channels (webhooks).</summary>
public sealed record ExternalAlertDetails(string AlertId, string StoreId, string StoreName, string AreaName, string EquipmentId,
    string EquipmentName, string AnomalyType, string Severity, bool IsCriticalLeakage, DateTime OccurredAtUtc);

/// <summary>Who a notification is for. Fields that do not apply (e.g. user id of a stored route) are null.</summary>
public sealed record NotificationRecipient(string? UserId, string? Name, string? Role, string? Email, string? Phone);

/// <summary>Delivery context handed to channels that relay through n8n (dispatch id, store, recipient, test flag).</summary>
public sealed record DispatchContext(string DispatchId, string StoreId, string? AlertId, NotificationRecipient Recipient, bool IsTest = false);

/// <summary>Human-readable description of an alert for external channels, plus its structured details.</summary>
public sealed record ExternalAlertMessage(string Subject, string Body, ExternalAlertDetails? Details = null, DispatchContext? Context = null);

/// <summary>
///     Third-party destinations that receive every CRITICAL alert of every store, in addition to the store's own routes
///     (e.g. a monitoring centre). Bound from "Notifications:CriticalEscalation".
/// </summary>
public sealed class CriticalEscalationSettings
{
    /// <summary>HTTPS endpoint receiving critical alerts as JSON (WEBHOOK channel).</summary>
    public string? WebhookUrl { get; set; }
    /// <summary>Phone number (E.164) receiving critical alerts by SMS.</summary>
    public string? SmsNumber { get; set; }
}

/// <summary>Outbound port: one external delivery channel (EMAIL, SMS, WEBHOOK).</summary>
public interface IExternalAlertChannel
{
    string Channel { get; }
    /// <summary>
    ///     False when no real provider is configured and messages are only written to the server log. Dispatches to such a
    ///     channel end as SKIPPED_UNCONFIGURED (never SENT) and hand over to the next fallback tier.
    /// </summary>
    bool IsConfigured => true;
    Task DeliverAsync(string destination, ExternalAlertMessage message, CancellationToken ct);
}

public sealed class AlertDispatcher(IAlertRoutingPolicyPort routing, IAlertDispatchRepository dispatches, IChannelOrderPort channelOrder,
    Microsoft.Extensions.Options.IOptions<CriticalEscalationSettings> escalation, ILogger<AlertDispatcher> logger,
    IWebhookDeliveryRepository? webhookDeliveries = null) : IAlertNotificationsFacade
{
    public const string DashboardPush = "DASHBOARD_PUSH";
    public const string Webhook = "WEBHOOK";
    public const string Sms = "SMS";

    public async Task<int> QueueExternal(AlertNotificationRequest alert, CancellationToken ct)
    {
        var storeId = alert.StoreId;
        var routes = (await routing.RoutesFor(storeId, alert.Severity, ct))
            .Where(r => r.Channel != DashboardPush && !string.IsNullOrEmpty(r.Destination)).ToList();
        // Routes are tiered by the owner's channel order; only the primary tier is delivered at once.
        var order = await channelOrder.OrderFor(storeId, ct);
        var present = order.Where(c => routes.Any(r => r.Channel == c)).ToList();
        int TierOf(string channel) { var i = present.IndexOf(channel); return i < 0 ? present.Count : i; }
        var tiered = routes.Select(r => (Route: r, Tier: TierOf(r.Channel))).ToList();
        if (alert.IsCritical)
        {
            // Configured third-party escalation for critical alerts, on top of the store's routes.
            foreach (var (channel, destination) in new[] { (Webhook, escalation.Value.WebhookUrl), (Sms, escalation.Value.SmsNumber) })
            {
                if (string.IsNullOrWhiteSpace(destination)) continue;
                if (destination.Trim().Length > 254) { logger.LogWarning("[Alerts] Critical escalation {Channel} destination is too long; ignored", channel); continue; }
                // Monitoring-centre escalation always goes out immediately, beside the primary tier.
                tiered.Add((new AlertRoute(channel, destination.Trim()), 0));
            }
        }
        if (tiered.Count == 0) return 0;
        var queued = await dispatches.RoutesOf(alert.AlertId, ct);
        var now = DateTime.UtcNow;
        var staged = 0;
        foreach (var (route, tier) in tiered.OrderBy(t => t.Tier).DistinctBy(t => (t.Route.Channel, t.Route.Destination)))
        {
            if (queued.Contains((route.Channel, route.Destination!))) continue;
            dispatches.Add(AlertDispatch.Queue(alert.AlertId, storeId, route.Channel, route.Destination!, now, tier, alert.IsCritical));
            staged++;
        }
        return staged;
    }

    public async Task<IReadOnlyList<AlertChannelDelivery>> Deliveries(string alertId, CancellationToken ct)
    {
        var rows = (await dispatches.OfAlert(alertId, ct)).OrderBy(d => d.Tier).ThenBy(d => d.CreatedAtUtc)
            .Select(d => new AlertChannelDelivery(d.Channel, d.Status, Mask(d.Channel, d.Destination), d.Tier, d.Attempts, d.CreatedAtUtc,
                d.SentAtUtc, d.LastError, d.RerouteReason, null)).ToList();
        if (webhookDeliveries != null)
            rows.AddRange((await webhookDeliveries.ForSubject(alertId, ct)).Select(w => new AlertChannelDelivery(N8n, w.Status, null, null,
                w.Attempts, w.CreatedAtUtc, w.SentAtUtc, w.LastError, null, w.EventName)));
        return rows;
    }

    public const string N8n = "N8N";

    /// <summary>Keeps enough of a destination to recognise it without exposing it in full.</summary>
    public static string Mask(string channel, string destination)
    {
        if (channel == Webhook && Uri.TryCreate(destination, UriKind.Absolute, out var uri)) return uri.Scheme + "://" + uri.Host + "/…";
        var at = destination.IndexOf('@');
        if (at > 0) return destination[..1] + "***" + destination[at..];
        return destination.Length <= 4 ? "****" : new string('*', destination.Length - 4) + destination[^4..];
    }

    public async Task<bool> HasExternalRoute(string storeId, string severity, CancellationToken ct) =>
        (await routing.RoutesFor(storeId, severity, ct)).Any(r => r.Channel != DashboardPush && !string.IsNullOrEmpty(r.Destination));

    /// <summary>
    ///     Whether the store lists DASHBOARD_PUSH for the severity. Informational only: the in-app realtime feed is always
    ///     pushed, whatever the external routes say.
    /// </summary>
    public async Task<bool> RoutesToDashboard(string storeId, string severity, CancellationToken ct) =>
        (await routing.RoutesFor(storeId, severity, ct)).Any(r => r.Channel == DashboardPush);
}
