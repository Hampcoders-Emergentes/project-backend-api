using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.SignalR.Client;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Microsoft.EntityFrameworkCore;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;
using static Electrolink.Backend.IntegrationTests.Infrastructure.TestChannels;

namespace Electrolink.Backend.IntegrationTests.Alerts;

/// <summary>Device clock tolerance, silent batch replays, in-app push independent of routes, and honest dispatch status.</summary>
[Collection(ApiCollection.Name)]
public sealed class TelemetryAndNotificationHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    private static string Iso(DateTime utc) => utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);

    [Fact]
    public async Task Reading_a_few_seconds_ahead_of_the_server_is_accepted_and_far_ahead_is_rejected()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);

        using var drifted = await PostReadingAsync(_client, equipment, Iso(DateTime.UtcNow.AddSeconds(5)), 0.05f);
        Assert.Equal(HttpStatusCode.NoContent, drifted.StatusCode);

        using var future = await PostReadingAsync(_client, equipment, Iso(DateTime.UtcNow.AddSeconds(60)), 0.05f);
        var body = await ReadJsonAsync(future, HttpStatusCode.BadRequest);
        Assert.Contains("10 seconds", body.Str("detail"));
    }

    [Fact]
    public async Task Batch_replay_of_old_critical_readings_is_recorded_without_push_or_n8n()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await using var hub = Hub(factory, manager.Token);
        var pushes = new Recorder(hub, "ReceiveAlert");
        await hub.StartAsync();
        await hub.InvokeAsync("JoinStore", storeId);

        var old = DateTime.UtcNow.AddMinutes(-30);
        using var replay = await PostBatchAsync(_client, equipment, [old, old.AddSeconds(8)], 0.75f);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);

        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.Equal(0, pushes.Count);
        var stored = await factory.QueryDb(db => db.Alerts.CountAsync(a => a.EquipmentId == equipment.EquipmentId));
        Assert.Equal(1, stored); // recorded once (the second replayed reading is folded in)
        Assert.Equal(0, await CriticalEvents(equipment.EquipmentId));
    }

    [Fact]
    public async Task ReceiveAlert_is_pushed_even_when_the_store_routes_have_no_DASHBOARD_PUSH()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendJsonAsync(_client, HttpMethod.Put, $"/api/v1/stores/{storeId}/notification-preferences", manager.Token, new
        {
            routes = new[]
            {
                new { channel = "EMAIL", destination = "ops@example.com", recipientRole = "STORE_MANAGER", urgencyLevels = new[] { "CRITICAL", "NON_CRITICAL" } }
            }
        }, HttpStatusCode.OK);

        await using var hub = Hub(factory, manager.Token);
        var pushes = new Recorder(hub, "ReceiveAlert");
        await hub.StartAsync();
        await hub.InvokeAsync("JoinStore", storeId);

        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-1), 0.75f);
        var alert = await pushes.WaitFor(a => a.GetProperty("equipmentId").GetString() == equipment.EquipmentId);
        var alertId = alert.GetProperty("id").GetString()!;

        // No SMTP in the test host, but n8n is active: the EMAIL dispatch is relayed through n8n and recorded as SENT.
        var status = await WaitForDispatchStatus(alertId);
        Assert.Equal("SENT", status);
        Assert.Equal(1, await CriticalEvents(equipment.EquipmentId)); // n8n is unaffected
    }

    [Fact]
    public async Task From_and_to_accept_seven_fractional_digits()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var to = DateTime.UtcNow;
        await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts?from={Uri.EscapeDataString(Iso(to.AddDays(-1)))}&to={Uri.EscapeDataString(Iso(to))}",
            manager.Token);
    }

    [Fact]
    public async Task Cors_exposes_Content_Disposition()
    {
        var manager = await SignUpManagerAsync(_client);
        using var request = Authorized(HttpMethod.Get, "/api/v1/profiles/me", manager.Token);
        request.Headers.Add("Origin", "http://localhost:4200");
        using var response = await _client.SendAsync(request);
        Assert.True(response.Headers.TryGetValues("Access-Control-Expose-Headers", out var exposed));
        Assert.Contains("Content-Disposition", string.Join(",", exposed!), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Reactivating_a_worker_clears_the_PIN_lockout()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        for (var i = 0; i < 5; i++)
            await _client.PostAsJsonAsync("/api/v1/auth/worker/sign-in", new { dni, pin = "9137" });
        using (var locked = await _client.PostAsJsonAsync("/api/v1/auth/worker/sign-in", new { dni, pin = WorkerPin }))
            Assert.Equal((HttpStatusCode)423, locked.StatusCode);

        var workers = await _client.SendAsync(Authorized(HttpMethod.Get, $"/api/v1/stores/{storeId}/workers", manager.Token));
        var workerId = System.Text.Json.Nodes.JsonNode.Parse(await workers.Content.ReadAsStringAsync())![0]!["workerId"]!.GetValue<string>();
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/workers/{workerId}/deactivation", manager.Token, null, HttpStatusCode.OK);
        var activated = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/workers/{workerId}/activation", manager.Token, null,
            HttpStatusCode.OK);
        Assert.False(activated["isLocked"]!.GetValue<bool>());

        await WorkerSignInAsync(_client, dni);
    }

    private Task<int> CriticalEvents(string equipmentId) => factory.QueryDb(async db =>
        (await db.Set<WebhookDelivery>().AsNoTracking().Where(d => d.EventName == "alert.critical.created").Select(d => d.Payload).ToListAsync())
        .Count(p => p.Contains(equipmentId, StringComparison.Ordinal)));

    private async Task<string?> WaitForDispatchStatus(string alertId)
    {
        // The dispatch worker runs every 15 s.
        for (var i = 0; i < 70; i++)
        {
            var status = await factory.QueryDb(db => db.AlertDispatches.AsNoTracking().Where(d => d.AlertId == alertId)
                .Select(d => d.Status).FirstOrDefaultAsync());
            if (status is not null and not "PENDING") return status;
            await Task.Delay(500);
        }
        return null;
    }
}
