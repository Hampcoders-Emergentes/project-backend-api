using Hampcoders.Electrolink.API.Notifications.Application;
using Hampcoders.Electrolink.API.Notifications.Infrastructure.Realtime;
using Microsoft.AspNetCore.SignalR;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Dispatch;

/// <summary>
///     Derives channel readiness from the providers actually registered at startup (the same decision the delivery code
///     uses), so the answer cannot drift from behaviour: EMAIL and SMS are delivered through SMTP / the SMS gateway or,
///     when those are absent, through n8n; they are log-only only when n8n is not configured either.
///     Only booleans leave this class.
/// </summary>
public sealed class NotificationChannelReadinessAdapter(IEnumerable<IExternalAlertChannel> channels, IServiceProvider services)
    : INotificationChannelReadinessPort
{
    public IReadOnlyList<NotificationChannelReadiness> Describe()
    {
        var external = channels.ToList();
        var email = external.OfType<EmailAlertChannel>().FirstOrDefault();
        var sms = external.FirstOrDefault(c => c.Channel == "SMS");
        var pushDelivered = services.GetService<IHubContext<AlertsHub>>() != null;
        var webhookDelivered = external.Any(c => c is WebhookAlertChannel);
        return
        [
            Readiness("EMAIL", email?.IsConfigured == true, email?.ViaSmtp == true ? "SMTP" : "N8N"),
            Readiness("SMS", sms?.IsConfigured == true, sms is HttpSmsGatewayAlertChannel ? "SMS_GATEWAY" : "N8N"),
            Readiness("DASHBOARD_PUSH", pushDelivered, "SIGNALR"),
            Readiness("WEBHOOK", webhookDelivered, "HTTPS_WEBHOOK", legacy: true)
        ];
    }

    private static NotificationChannelReadiness Readiness(string channel, bool delivered, string provider, bool legacy = false) =>
        new(channel, delivered ? NotificationDeliveryMode.Delivered : NotificationDeliveryMode.LogOnly, delivered,
            delivered ? provider : "NONE", legacy);
}
