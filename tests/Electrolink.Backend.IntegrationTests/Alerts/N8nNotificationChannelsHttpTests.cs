using System.Net;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;
using static Electrolink.Backend.IntegrationTests.Infrastructure.TestChannels;

namespace Electrolink.Backend.IntegrationTests.Alerts;

/// <summary>
///     With n8n configured and no SMTP / SMS gateway (the test host), EMAIL and SMS are delivered through n8n:
///     channel readiness says DELIVERED, store dispatches enqueue notification.dispatch.requested and end SENT, and a manager
///     can send a test notification.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class N8nNotificationChannelsHttpTests(ElectroLinkApiFactory factory)
{
    private const string Event = "notification.dispatch.requested";
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Channels_report_EMAIL_and_SMS_as_delivered_through_n8n_and_WEBHOOK_as_legacy()
    {
        var manager = await SignUpManagerAsync(_client);
        var body = await GetJsonAsync(_client, "/api/v1/notification-channels", manager.Token);
        var items = body["items"]!.AsArray().Select(i => i!.AsObject()).ToDictionary(i => i.Str("channel")!);

        foreach (var channel in new[] { "EMAIL", "SMS" })
        {
            Assert.Equal("DELIVERED", items[channel].Str("deliveryMode"));
            Assert.True(items[channel]["configured"]!.GetValue<bool>());
            Assert.Equal("N8N", items[channel].Str("provider"));
        }
        Assert.Equal("SIGNALR", items["DASHBOARD_PUSH"].Str("provider"));
        Assert.True(items["WEBHOOK"]["legacy"]!.GetValue<bool>());
        Assert.False(items["EMAIL"]["legacy"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("EMAIL", "ops@example.com")]
    [InlineData("SMS", "+51912345678")]
    public async Task Store_dispatch_is_enqueued_to_n8n_and_marked_SENT(string channel, string destination)
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendJsonAsync(_client, HttpMethod.Put, $"/api/v1/stores/{storeId}/notification-preferences", manager.Token, new
        {
            routes = new[]
            {
                new { channel, destination, recipientRole = "STORE_MANAGER", recipientName = "Ana", urgencyLevels = new[] { "CRITICAL", "NON_CRITICAL" } }
            }
        }, HttpStatusCode.OK);

        await using var hub = Hub(factory, manager.Token);
        var pushes = new Recorder(hub, "ReceiveAlert");
        await hub.StartAsync();
        await hub.InvokeAsync("JoinStore", storeId);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-1), 0.75f);
        var alertId = (await pushes.WaitFor(a => a.GetProperty("equipmentId").GetString() == equipment.EquipmentId)).GetProperty("id").GetString()!;

        // The dispatch worker runs every 15 s.
        string? status = null;
        for (var i = 0; i < 70 && status is null or "PENDING"; i++)
        {
            status = await factory.QueryDb(db => db.AlertDispatches.AsNoTracking().Where(d => d.AlertId == alertId).Select(d => d.Status).FirstOrDefaultAsync());
            if (status is null or "PENDING") await Task.Delay(500);
        }
        Assert.Equal("SENT", status);

        var payload = await DispatchEvents(p => p["data"]!["alertId"]?.GetValue<string>() == alertId);
        var data = payload["data"]!;
        Assert.Equal(channel, data["channel"]!.GetValue<string>());
        Assert.Equal(storeId, data["storeId"]!.GetValue<string>());
        Assert.StartsWith("dispatch-", data["dispatchId"]!.GetValue<string>());
        Assert.Equal("Ana", data["recipient"]!["name"]!.GetValue<string>());
        Assert.Equal("STORE_MANAGER", data["recipient"]!["role"]!.GetValue<string>());
        Assert.Equal(destination, data["recipient"]![channel == "EMAIL" ? "email" : "phone"]!.GetValue<string>());
        Assert.Equal(equipment.EquipmentId, data["alert"]!["equipmentId"]!.GetValue<string>());
        Assert.False(data["test"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Test_notification_defaults_to_the_managers_email_and_is_queued_to_n8n()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var result = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/notification-routes/test", manager.Token,
            new { channel = "EMAIL" }, HttpStatusCode.Accepted);

        Assert.Equal("QUEUED", result.Str("status"));
        Assert.Equal("N8N", result.Str("provider"));
        var dispatchId = result.Str("dispatchId")!;
        var data = (await DispatchEvents(p => p["data"]!["dispatchId"]?.GetValue<string>() == dispatchId))["data"]!;
        Assert.True(data["test"]!.GetValue<bool>());
        Assert.Equal("EMAIL", data["channel"]!.GetValue<string>());
        Assert.Equal(manager.UserId, data["recipient"]!["userId"]!.GetValue<string>());
        Assert.StartsWith("manager-", data["recipient"]!["email"]!.GetValue<string>());
    }

    [Fact]
    public async Task Test_notification_for_SMS_uses_the_profile_phone_or_an_explicit_one()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var url = $"/api/v1/stores/{storeId}/notification-routes/test";

        var byProfile = await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new { channel = "SMS" }, HttpStatusCode.Accepted);
        var profileData = (await DispatchEvents(p => p["data"]!["dispatchId"]?.GetValue<string>() == byProfile.Str("dispatchId")))["data"]!;
        Assert.Equal("+51987654321", profileData["recipient"]!["phone"]!.GetValue<string>());

        var explicitPhone = await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token,
            new { channel = "sms", recipientPhone = "+51911112222" }, HttpStatusCode.Accepted);
        var data = (await DispatchEvents(p => p["data"]!["dispatchId"]?.GetValue<string>() == explicitPhone.Str("dispatchId")))["data"]!;
        Assert.Equal("+51911112222", data["recipient"]!["phone"]!.GetValue<string>());
    }

    [Fact]
    public async Task Test_notification_rejects_bad_input_foreign_stores_and_workers()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var url = $"/api/v1/stores/{storeId}/notification-routes/test";

        await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new { channel = "WEBHOOK" }, HttpStatusCode.BadRequest);
        await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new { channel = "EMAIL", recipientEmail = "not-an-email" }, HttpStatusCode.BadRequest);
        await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new { channel = "SMS", recipientPhone = "987654321" }, HttpStatusCode.BadRequest);

        var (otherManager, _, _) = await ManagerWithWorkerAsync(_client);
        await SendJsonAsync(_client, HttpMethod.Post, url, otherManager.Token, new { channel = "EMAIL" }, HttpStatusCode.NotFound);

        var worker = await WorkerSignInAsync(_client, dni);
        await SendJsonAsync(_client, HttpMethod.Post, url, worker.Token, new { channel = "EMAIL" }, HttpStatusCode.Forbidden);
    }

    /// <summary>The newest queued notification.dispatch.requested payload matching <paramref name="match"/>.</summary>
    private async Task<JsonNode> DispatchEvents(Func<JsonNode, bool> match)
    {
        var payloads = await factory.QueryDb(db => db.Set<WebhookDelivery>().AsNoTracking().Where(d => d.EventName == Event)
            .OrderByDescending(d => d.CreatedAtUtc).Select(d => d.Payload).ToListAsync());
        return payloads.Select(p => JsonNode.Parse(p)!).First(match);
    }
}
