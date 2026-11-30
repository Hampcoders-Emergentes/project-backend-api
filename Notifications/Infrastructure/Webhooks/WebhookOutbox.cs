using System.Text.Json;
using System.Text.Json.Serialization;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Webhooks;

/// <summary>
///     Writes platform events into the webhook outbox (same DbContext as the caller, so they commit together).
///     Body: { id, event, occurredAtUtc, storeId, data }; "id" doubles as the delivery id for de-duplication in n8n.
/// </summary>
public sealed class WebhookOutbox(IWebhookDeliveryRepository deliveries, IOptions<N8nSettings> settings, ILogger<WebhookOutbox> logger)
    : IWebhookEventPublisher
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public void Enqueue(string eventName, string? storeId, object data, string? subjectId = null)
    {
        if (!WebhookEvents.All.Contains(eventName)) throw new ArgumentException($"Unknown webhook event '{eventName}'.", nameof(eventName));
        if (settings.Value.EndpointFor(eventName) == null)
        {
            logger.LogDebug("[Webhooks] {Event} not routed (n8n not configured)", eventName);
            return;
        }
        var now = DateTime.UtcNow;
        var id = "evt-" + Guid.NewGuid().ToString("N");
        var payload = JsonSerializer.Serialize(new { id, @event = eventName, occurredAtUtc = now, storeId, data }, Json);
        deliveries.Add(WebhookDelivery.Queue(id, eventName, storeId, payload, now, subjectId));
    }
}
