using System.Net;
using System.Text;
using System.Text.Json;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Hampcoders.Electrolink.API.Notifications.Infrastructure.Webhooks;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Electrolink.Backend.UnitTests.Notifications.Infrastructure.Webhooks;

public class N8nSettingsTests
{
    [Fact]
    public void EndpointFor_WithBaseUrlOnly_UsesSharedDefaultPath()
    {
        // Arrange
        var settings = new N8nSettings { BaseUrl = "http://n8n.railway.internal:5678/" };

        // Act
        var endpoint = settings.EndpointFor(WebhookEvents.AlertResolved);

        // Assert
        Assert.Equal("http://n8n.railway.internal:5678/webhook/electrolink/events", endpoint!.ToString());
    }

    [Fact]
    public void EndpointFor_DefaultPathWithEventPlaceholder_UsesPerEventPath()
    {
        // Arrange
        var settings = new N8nSettings { BaseUrl = "https://n8n.example.com", DefaultPath = "/webhook/{event}" };

        // Act
        var endpoint = settings.EndpointFor(WebhookEvents.AlertResolved);

        // Assert
        Assert.Equal("https://n8n.example.com/webhook/alert.resolved", endpoint!.ToString());
    }

    [Fact]
    public void EndpointFor_EmptyRouteEntry_FallsBackToDefaultPath()
    {
        // Arrange
        var settings = new N8nSettings { BaseUrl = "https://n8n.example.com", Routes = { ["alert_resolved"] = "" } };

        // Act
        var endpoint = settings.EndpointFor(WebhookEvents.AlertResolved);

        // Assert
        Assert.Equal("https://n8n.example.com/webhook/electrolink/events", endpoint!.ToString());
    }

    [Fact]
    public void EndpointFor_WithUnderscoreRouteKey_UsesConfiguredRelativePath()
    {
        // Arrange
        var settings = new N8nSettings { BaseUrl = "https://n8n.example.com", Routes = { ["alert_critical_created"] = "/webhook/critical" } };

        // Act
        var endpoint = settings.EndpointFor(WebhookEvents.AlertCriticalCreated);

        // Assert
        Assert.Equal("https://n8n.example.com/webhook/critical", endpoint!.ToString());
    }

    [Fact]
    public void EndpointFor_WithAbsoluteRoute_IgnoresBaseUrl()
    {
        // Arrange
        var settings = new N8nSettings { BaseUrl = "https://n8n.example.com", Routes = { [WebhookEvents.DeviceOffline] = "https://hooks.example.org/offline" } };

        // Act
        var endpoint = settings.EndpointFor(WebhookEvents.DeviceOffline);

        // Assert
        Assert.Equal("https://hooks.example.org/offline", endpoint!.ToString());
    }

    [Fact]
    public void EndpointFor_WhenNotConfigured_ReturnsNull()
    {
        // Arrange
        var settings = new N8nSettings();

        // Act
        var endpoint = settings.EndpointFor(WebhookEvents.DeviceOffline);

        // Assert
        Assert.Null(endpoint);
    }
}

public class N8nEndpointPolicyTests
{
    [Theory]
    [InlineData("http://n8n.railway.internal:5678/webhook/x", true)]
    [InlineData("https://n8n.example.com/webhook/x", true)]
    [InlineData("http://localhost:5678/webhook/x", true)]
    [InlineData("http://127.0.0.1:5678/webhook/x", true)]
    [InlineData("http://n8n.example.com/webhook/x", false)]
    [InlineData("https://user:pass@n8n.example.com/webhook/x", false)]
    [InlineData("ftp://n8n.railway.internal/webhook/x", false)]
    public void IsAllowed_ForDestination_MatchesPolicy(string url, bool expected)
    {
        // Arrange
        var uri = new Uri(url);

        // Act
        var allowed = N8nEndpointPolicy.IsAllowed(uri);

        // Assert
        Assert.Equal(expected, allowed);
    }

    [Fact]
    public void Validate_EnabledWithoutSigningSecret_ReportsError()
    {
        // Arrange
        var settings = new N8nSettings { BaseUrl = "https://n8n.example.com" };

        // Act
        var errors = N8nEndpointPolicy.Validate(settings, WebhookEvents.All);

        // Assert
        Assert.Contains(errors, e => e.Contains("SigningSecret"));
    }

    [Fact]
    public void Validate_PublicPlainHttpBaseUrl_ReportsError()
    {
        // Arrange
        var settings = new N8nSettings { BaseUrl = "http://n8n.example.com", SigningSecret = new string('s', 32) };

        // Act
        var errors = N8nEndpointPolicy.Validate(settings, [WebhookEvents.AlertResolved]);

        // Assert
        Assert.Single(errors);
    }

    [Fact]
    public void Validate_WhenDisabled_ReportsNothing()
    {
        // Arrange
        var settings = new N8nSettings();

        // Act
        var errors = N8nEndpointPolicy.Validate(settings, WebhookEvents.All);

        // Assert
        Assert.Empty(errors);
    }
}

public class N8nWebhookDispatcherTests
{
    private const string Secret = "0123456789abcdef0123456789abcdef";

    private sealed class RecordingHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public byte[] Body { get; private set; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = await request.Content!.ReadAsByteArrayAsync(ct);
            return new HttpResponseMessage(status);
        }
    }

    private static (N8nWebhookDispatcher Sut, RecordingHandler Handler) CreateSut(HttpStatusCode status = HttpStatusCode.OK)
    {
        var handler = new RecordingHandler(status);
        var http = new Fake<IHttpClientFactory>().Returns(nameof(IHttpClientFactory.CreateClient), new HttpClient(handler));
        var settings = Options.Create(new N8nSettings { BaseUrl = "http://n8n.railway.internal:5678", SigningSecret = Secret });
        return (new N8nWebhookDispatcher(http.Object, settings), handler);
    }

    private static WebhookDelivery Delivery() =>
        WebhookDelivery.Queue("evt-1", WebhookEvents.AlertResolved, "store-1", "{\"id\":\"evt-1\"}", DateTime.UtcNow);

    [Fact]
    public void Sign_KnownVector_MatchesHmacSha256()
    {
        // Arrange
        var body = Encoding.UTF8.GetBytes("The quick brown fox jumps over the lazy dog");

        // Act
        var signature = N8nWebhookDispatcher.Sign("key", body);

        // Assert
        Assert.Equal("sha256=f7bc83f430538424b13298e6aa6fb143ef4d59a14946175997479dbc2d1a3cd8", signature);
    }

    [Fact]
    public async Task SendAsync_Success_PostsSignedBodyToEventEndpoint()
    {
        // Arrange
        var (sut, handler) = CreateSut();

        // Act
        await sut.SendAsync(Delivery(), CancellationToken.None);

        // Assert
        Assert.Equal(("http://n8n.railway.internal:5678/webhook/electrolink/events", N8nWebhookDispatcher.Sign(Secret, handler.Body)),
            (handler.Request!.RequestUri!.ToString(), handler.Request.Headers.GetValues(N8nWebhookDispatcher.SignatureHeader).Single()));
    }

    [Fact]
    public async Task SendAsync_Success_SendsEventAndDeliveryHeaders()
    {
        // Arrange
        var (sut, handler) = CreateSut();

        // Act
        await sut.SendAsync(Delivery(), CancellationToken.None);

        // Assert
        Assert.Equal((WebhookEvents.AlertResolved, "evt-1"),
            (handler.Request!.Headers.GetValues("X-Electrolink-Event").Single(), handler.Request.Headers.GetValues("X-Electrolink-Delivery").Single()));
    }

    [Fact]
    public async Task SendAsync_ErrorStatus_ThrowsWithStatusCode()
    {
        // Arrange
        var (sut, _) = CreateSut(HttpStatusCode.ServiceUnavailable);

        // Act
        var exception = await Assert.ThrowsAsync<WebhookDeliveryException>(() => sut.SendAsync(Delivery(), CancellationToken.None));

        // Assert
        Assert.Equal(503, exception.StatusCode);
    }
}

public class WebhookOutboxTests
{
    private readonly Fake<IWebhookDeliveryRepository> _deliveries = new();

    private WebhookOutbox CreateSut(N8nSettings settings) =>
        new(_deliveries.Object, Options.Create(settings), NullLogger<WebhookOutbox>.Instance);

    [Fact]
    public void Enqueue_WhenN8nNotConfigured_AddsNothing()
    {
        // Arrange
        var sut = CreateSut(new N8nSettings());

        // Act
        sut.Enqueue(WebhookEvents.DeviceOffline, "store-1", new { deviceId = "dev-1" });

        // Assert
        Assert.Empty(_deliveries.Calls);
    }

    [Fact]
    public void Enqueue_WhenConfigured_QueuesEnvelopeWithCamelCaseData()
    {
        // Arrange
        var sut = CreateSut(new N8nSettings { BaseUrl = "https://n8n.example.com", SigningSecret = new string('s', 32) });

        // Act
        sut.Enqueue(WebhookEvents.DeviceOffline, "store-1", new { DeviceId = "dev-1" });

        // Assert
        var delivery = _deliveries.CallsTo(nameof(IWebhookDeliveryRepository.Add)).Single().Arg<WebhookDelivery>();
        var json = JsonDocument.Parse(delivery.Payload).RootElement;
        Assert.Equal((WebhookEvents.DeviceOffline, "store-1", "dev-1", delivery.Id),
            (json.GetProperty("event").GetString(), json.GetProperty("storeId").GetString(),
                json.GetProperty("data").GetProperty("deviceId").GetString(), json.GetProperty("id").GetString()));
    }

    [Fact]
    public void Enqueue_UnknownEvent_ThrowsArgumentException()
    {
        // Arrange
        var sut = CreateSut(new N8nSettings { BaseUrl = "https://n8n.example.com" });

        // Act
        var act = () => sut.Enqueue("alert.unknown", null, new { });

        // Assert
        Assert.Throws<ArgumentException>(act);
    }
}

public class WebhookDeliveryTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void MarkAttemptFailed_FirstFailure_RetriesAfterThirtySeconds()
    {
        // Arrange
        var delivery = WebhookDelivery.Queue("evt-1", WebhookEvents.AlertResolved, null, "{}", Now);

        // Act
        delivery.MarkAttemptFailed("boom", 500, Now);

        // Assert
        Assert.Equal((WebhookDelivery.Pending, Now.AddSeconds(30)), (delivery.Status, delivery.NextAttemptAtUtc));
    }

    [Fact]
    public void MarkAttemptFailed_WhenAttemptsExhausted_DeadLettersAsFailed()
    {
        // Arrange
        var delivery = WebhookDelivery.Queue("evt-1", WebhookEvents.AlertResolved, null, "{}", Now);

        // Act
        for (var i = 0; i < WebhookDelivery.Retry.MaxAttempts; i++) delivery.MarkAttemptFailed("boom", 500, Now);

        // Assert
        Assert.Equal(WebhookDelivery.Failed, delivery.Status);
    }
}
