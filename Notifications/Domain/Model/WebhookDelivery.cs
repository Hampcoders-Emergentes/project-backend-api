using Hampcoders.Electrolink.API.Shared.Domain.Model;

namespace Hampcoders.Electrolink.API.Notifications.Domain.Model;

/// <summary>
///     Transactional outbox row: one platform event to deliver to the n8n automation workflows. Written in the same
///     transaction as the change that produced it, then posted by the webhook worker with retries; FAILED is the dead letter.
/// </summary>
public sealed class WebhookDelivery
{
    public const string Pending = "PENDING";
    public const string Sent = "SENT";
    public const string Failed = "FAILED";
    public static readonly DeliveryRetryPolicy Retry = new(8, TimeSpan.FromSeconds(30), TimeSpan.FromHours(1));

    public string Id { get; private set; } = null!;
    public string EventName { get; private set; } = null!;
    public string? StoreId { get; private set; }
    /// <summary>Record the event is about (an alert id for alert events); null when not tracked.</summary>
    public string? SubjectId { get; private set; }
    /// <summary>The exact JSON body that is signed and posted.</summary>
    public string Payload { get; private set; } = null!;
    public string Status { get; private set; } = Pending;
    public int Attempts { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime NextAttemptAtUtc { get; private set; }
    public DateTime? SentAtUtc { get; private set; }
    public int? LastStatusCode { get; private set; }
    public string? LastError { get; private set; }
    private WebhookDelivery() { }

    public static WebhookDelivery Queue(string id, string eventName, string? storeId, string payload, DateTime nowUtc, string? subjectId = null)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(eventName) || string.IsNullOrWhiteSpace(payload))
            throw new ArgumentException("A webhook delivery needs an id, an event name and a payload.");
        return new() { Id = id, EventName = eventName, StoreId = storeId, Payload = payload, CreatedAtUtc = nowUtc, NextAttemptAtUtc = nowUtc,
            SubjectId = subjectId };
    }

    public void MarkSent(int statusCode, DateTime nowUtc)
    {
        Attempts++;
        Status = Sent;
        SentAtUtc = nowUtc;
        LastStatusCode = statusCode;
        LastError = null;
    }

    public void MarkAttemptFailed(string error, int? statusCode, DateTime nowUtc)
    {
        Attempts++;
        LastStatusCode = statusCode;
        LastError = error.Length > 500 ? error[..500] : error;
        if (Retry.IsExhausted(Attempts)) { Status = Failed; return; }
        NextAttemptAtUtc = Retry.NextAttemptAt(Attempts, nowUtc);
    }
}

public interface IWebhookDeliveryRepository
{
    void Add(WebhookDelivery delivery);
    Task<List<WebhookDelivery>> Due(DateTime nowUtc, int take, CancellationToken ct);
    /// <summary>Deliveries of events about one record, oldest first (no tracking).</summary>
    Task<List<WebhookDelivery>> ForSubject(string subjectId, CancellationToken ct);
    Task Save(CancellationToken ct);
}
