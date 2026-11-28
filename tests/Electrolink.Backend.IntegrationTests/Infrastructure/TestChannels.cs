using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace Electrolink.Backend.IntegrationTests.Infrastructure;

/// <summary>Realtime, device and Stripe channels used by several HTTP test classes.</summary>
public static class TestChannels
{
    public static readonly TimeSpan PushWait = TimeSpan.FromSeconds(15);

    /// <summary>SignalR connection to /hubs/alerts through the in-memory test server (long polling).</summary>
    public static HubConnection Hub(ElectroLinkApiFactory factory, string token) => new HubConnectionBuilder()
        .WithUrl(new Uri(factory.Server.BaseAddress, "hubs/alerts"), options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
            options.AccessTokenProvider = () => Task.FromResult<string?>(token);
        })
        .Build();

    /// <summary>Collects every payload of one hub event, so a test can wait for the one it expects.</summary>
    public sealed class Recorder
    {
        private readonly List<JsonElement> _items = [];
        private readonly SemaphoreSlim _signal = new(0);

        public Recorder(HubConnection connection, string eventName) =>
            connection.On<JsonElement>(eventName, payload =>
            {
                lock (_items) _items.Add(payload);
                _signal.Release();
            });

        public async Task<JsonElement> WaitFor(Func<JsonElement, bool> match)
        {
            var deadline = DateTime.UtcNow + PushWait;
            while (true)
            {
                lock (_items)
                {
                    var found = _items.FirstOrDefault(match);
                    if (found.ValueKind != JsonValueKind.Undefined) return found;
                }
                var left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero || !await _signal.WaitAsync(left))
                    throw new TimeoutException("The expected realtime event was not received.");
            }
        }

        public int Count { get { lock (_items) return _items.Count; } }
    }

    /// <summary>Posts one reading and returns the raw response (for clock and validation tests).</summary>
    public static async Task<HttpResponseMessage> PostReadingAsync(HttpClient client, MonitoredEquipment equipment, string timestamp,
        float leakageAmps, string? readingId = null)
    {
        var json = $$"""
            {"readingId":"{{readingId ?? "r-" + Guid.NewGuid().ToString("N")}}","timestamp":"{{timestamp}}","voltage":220,"current":5,
             "powerFactor":0.95,"frequency":60,"leakageCurrentAmps":{{leakageAmps.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}
            """;
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/devices/me/readings")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-Device-Key", equipment.DeviceKey);
        return await client.SendAsync(request);
    }

    /// <summary>Posts a batch replay of readings with the given capture times.</summary>
    public static async Task<HttpResponseMessage> PostBatchAsync(HttpClient client, MonitoredEquipment equipment, IEnumerable<DateTime> capturedAtUtc,
        float leakageAmps)
    {
        var readings = capturedAtUtc.Select(t => new
        {
            readingId = $"b-{Guid.NewGuid():N}", timestamp = t, voltage = 220f, current = 5f, powerFactor = 0.95f, frequency = 60f,
            leakageCurrentAmps = leakageAmps
        }).ToList();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/devices/me/readings/batch") { Content = JsonContent.Create(new { readings }) };
        request.Headers.Add("X-Device-Key", equipment.DeviceKey);
        return await client.SendAsync(request);
    }

    /// <summary>Posts a Stripe event (accepted by <see cref="TestPaymentProvider"/>) and returns the status code.</summary>
    public static async Task<HttpStatusCode> PostStripeEventAsync(HttpClient client, string type, object dataObject)
    {
        var json = JsonSerializer.Serialize(new { id = $"evt_{Guid.NewGuid():N}", type, data = new { @object = dataObject } });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/stripe")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Stripe-Signature", TestPaymentProvider.Signature);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }
}
