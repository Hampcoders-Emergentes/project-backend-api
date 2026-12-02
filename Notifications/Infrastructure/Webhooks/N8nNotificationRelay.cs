using Hampcoders.Electrolink.API.Notifications.Application;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Webhooks;

/// <summary>
///     Hands EMAIL / SMS store notifications to n8n through the webhook outbox (event notification.dispatch.requested) when no
///     direct SMTP / SMS gateway is configured. The outbox row joins the caller's unit of work and is delivered, signed with
///     the usual n8n HMAC headers, by <see cref="WebhookDeliveryWorker"/>.
///     Body data: { dispatchId, storeId, alertId, channel, recipient: { userId, name, role, email, phone }, alert, subject, text, test }.
/// </summary>
public sealed class N8nNotificationRelay(IWebhookEventPublisher outbox, IOptions<N8nSettings> settings)
{
    /// <summary>True when n8n routes notification.dispatch.requested somewhere.</summary>
    public bool IsActive => settings.Value.EndpointFor(WebhookEvents.NotificationDispatchRequested) != null;

    public void Relay(string channel, string destination, ExternalAlertMessage message)
    {
        var context = message.Context ?? throw new InvalidOperationException("n8n relay needs a dispatch context.");
        var recipient = context.Recipient with
        {
            Email = channel == "EMAIL" ? destination : context.Recipient.Email,
            Phone = channel == "SMS" ? destination : context.Recipient.Phone
        };
        outbox.Enqueue(WebhookEvents.NotificationDispatchRequested, context.StoreId, new
        {
            dispatchId = context.DispatchId,
            storeId = context.StoreId,
            alertId = context.AlertId,
            channel,
            recipient = new { recipient.UserId, recipient.Name, recipient.Role, recipient.Email, recipient.Phone },
            alert = message.Details,
            subject = message.Subject,
            text = message.Body,
            test = context.IsTest
        }, context.AlertId ?? context.DispatchId);
    }
}
