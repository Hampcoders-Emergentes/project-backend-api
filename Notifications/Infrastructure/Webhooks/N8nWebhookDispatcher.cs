using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Webhooks;

public sealed class WebhookDeliveryException(string message, int? statusCode = null) : Exception(message)
{
    public int? StatusCode { get; } = statusCode;
}

/// <summary>
///     Posts one outbox row to its n8n endpoint. Headers: X-Electrolink-Event, X-Electrolink-Delivery,
///     X-Electrolink-Timestamp (unix seconds), X-Electrolink-Signature: sha256=hex(HMAC_SHA256(secret, body)) and
///     X-Electrolink-Signature-V2: sha256=hex(HMAC_SHA256(secret, "{timestamp}.{body}")). The V2 signature also covers the
///     timestamp, so a receiver can reject replays of an old delivery. Redirects are not followed; any non-2xx answer is a
///     failed attempt.
/// </summary>
public sealed class N8nWebhookDispatcher(IHttpClientFactory http, IOptions<N8nSettings> settings)
{
    public const string ClientName = "n8n";
    public const string SignatureHeader = "X-Electrolink-Signature";
    public const string SignatureV2Header = "X-Electrolink-Signature-V2";
    public const string TimestampHeader = "X-Electrolink-Timestamp";

    public async Task<int> SendAsync(WebhookDelivery delivery, CancellationToken ct)
    {
        var options = settings.Value;
        var endpoint = options.EndpointFor(delivery.EventName) ?? throw new WebhookDeliveryException($"No n8n route for {delivery.EventName}.");
        if (!N8nEndpointPolicy.IsAllowed(endpoint)) throw new WebhookDeliveryException("The n8n endpoint is not an allowed destination.");
        var body = Encoding.UTF8.GetBytes(delivery.Payload);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
        request.Headers.Add("X-Electrolink-Event", delivery.EventName);
        request.Headers.Add("X-Electrolink-Delivery", delivery.Id);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        request.Headers.Add(TimestampHeader, timestamp);
        if (!string.IsNullOrEmpty(options.SigningSecret))
        {
            request.Headers.Add(SignatureHeader, Sign(options.SigningSecret, body));
            request.Headers.Add(SignatureV2Header, SignWithTimestamp(options.SigningSecret, timestamp, body));
        }
        var client = http.CreateClient(ClientName);
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 1, 60));
        using var response = await client.SendAsync(request, ct);
        var status = (int)response.StatusCode;
        if (!response.IsSuccessStatusCode) throw new WebhookDeliveryException($"n8n answered {status}.", status);
        return status;
    }

    public static string Sign(string secret, byte[] body) =>
        "sha256=" + Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body)).ToLowerInvariant();

    /// <summary>sha256=hex(HMAC_SHA256(secret, UTF8(timestamp) + "." + body)).</summary>
    public static string SignWithTimestamp(string secret, string timestamp, byte[] body)
    {
        var signed = new byte[timestamp.Length + 1 + body.Length];
        Encoding.UTF8.GetBytes(timestamp, signed);
        signed[timestamp.Length] = (byte)'.';
        body.CopyTo(signed, timestamp.Length + 1);
        return Sign(secret, signed);
    }
}
