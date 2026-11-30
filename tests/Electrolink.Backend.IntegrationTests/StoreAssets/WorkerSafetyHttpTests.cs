using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR.Client;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;
using static Electrolink.Backend.IntegrationTests.Infrastructure.TestChannels;

namespace Electrolink.Backend.IntegrationTests.StoreAssets;

/// <summary>Worker mobile safety endpoints: equipment risk, area safety status, shutdown protocol, incident guide, panel pause and worker alert acknowledgement.</summary>
[Collection(ApiCollection.Name)]
public sealed class WorkerSafetyHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Equipment_list_and_detail_carry_risk_and_flag_unsupervised_and_do_not_operate()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var monitored = await MonitoredEquipmentAsync(_client, manager.Token, storeId); // area Kitchen, Fryer with ESP32
        var unmonitored = await CreateEquipmentAsync(_client, manager.Token, storeId, monitored.AreaId, "Oven");
        await SendReadingAsync(_client, monitored, DateTime.UtcNow.AddSeconds(-5), 0.75f); // critical leakage
        var worker = await WorkerSignInAsync(_client, dni);

        var items = (await GetJsonAsync(_client, "/api/v1/workers/me/equipment", worker.Token))["items"]!.AsArray()
            .Select(i => i!.AsObject()).ToDictionary(i => i.Str("equipmentId")!);
        var fryer = items[monitored.EquipmentId];
        Assert.Equal(("CRITICAL_RISK", "ANOMALY"), (fryer.Str("riskLevel"), fryer.Str("operationalState")));
        Assert.True(fryer["doNotOperate"]!.GetValue<bool>());
        Assert.True(fryer["isSupervised"]!.GetValue<bool>());
        var oven = items[unmonitored];
        Assert.Equal(("UNKNOWN", "UNKNOWN"), (oven.Str("riskLevel"), oven.Str("operationalState")));
        Assert.False(oven["isSupervised"]!.GetValue<bool>());
        Assert.False(oven["doNotOperate"]!.GetValue<bool>());
        Assert.Contains("Manager", oven.Str("recommendation"));

        var detail = await GetJsonAsync(_client, $"/api/v1/workers/me/equipment/{monitored.EquipmentId}/risk-level", worker.Token);
        Assert.Equal("CRITICAL_RISK", detail.Str("riskLevel"));
        Assert.NotEmpty(detail["reasons"]!.AsArray());
        Assert.NotNull(detail["lastReading"]);
    }

    [Fact]
    public async Task Area_is_unsafe_when_energized_unverified_without_signal_and_safe_when_de_energized()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var monitored = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        var worker = await WorkerSignInAsync(_client, dni);
        var url = $"/api/v1/workers/me/areas/{monitored.AreaId}/safety-status";

        // No telemetry yet: cannot be verified.
        var unverified = await GetJsonAsync(_client, url, worker.Token);
        Assert.Equal("UNVERIFIED", unverified.Str("status"));
        Assert.False(unverified["isSafeToClean"]!.GetValue<bool>());
        Assert.Contains("Manager", unverified.Str("recommendation"));

        // Drawing 5 A: energized.
        await SendReadingAsync(_client, monitored, DateTime.UtcNow.AddSeconds(-20), 0f);
        var energized = await GetJsonAsync(_client, url, worker.Token);
        Assert.Equal("UNSAFE", energized.Str("status"));
        Assert.Equal("ENERGIZED", energized["equipment"]![0]!.AsObject().Str("status"));
        Assert.Contains(energized["reasons"]!.AsArray(), r => r!.GetValue<string>().StartsWith("Fryer:"));

        // De-energized and nothing else blocks cleaning.
        await SendRawReadingAsync(monitored, DateTime.UtcNow.AddSeconds(-2), current: 0f);
        var safe = await GetJsonAsync(_client, url, worker.Token);
        Assert.Equal("SAFE", safe.Str("status"));
        Assert.True(safe["isSafeToClean"]!.GetValue<bool>());

        // An area with no equipment cannot be verified.
        var empty = await CreateAreaAsync(_client, manager.Token, storeId, "Storage");
        Assert.Equal("UNVERIFIED", (await GetJsonAsync(_client, $"/api/v1/workers/me/areas/{empty}/safety-status", worker.Token)).Str("status"));
    }

    [Fact]
    public async Task Default_protocol_tells_the_worker_not_to_manipulate_and_custom_one_lists_its_steps()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var area = await CreateAreaAsync(_client, manager.Token, storeId, "Kitchen");
        var fryer = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Fryer");
        var worker = await WorkerSignInAsync(_client, dni);
        var url = $"/api/v1/workers/me/equipment/{fryer}/shutdown-protocol";

        var generic = await GetJsonAsync(_client, url, worker.Token);
        Assert.True(generic["isDefault"]!.GetValue<bool>());
        Assert.True(generic["notifyManager"]!.GetValue<bool>());
        Assert.Contains("Do not manipulate", generic.Str("instruction"));
        Assert.Equal(area, generic.Str("areaId"));

        var managerView = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/areas/{area}/equipment/{fryer}/shutdown-protocol", manager.Token);
        Assert.True(managerView["isDefault"]!.GetValue<bool>());

        await SendJsonAsync(_client, HttpMethod.Put, $"/api/v1/stores/{storeId}/areas/{area}/equipment/{fryer}/shutdown-protocol", manager.Token,
            new
            {
                shutdownSteps = new[] { "Turn the fryer knob to OFF", "Switch breaker B3 to OFF" },
                emergencyIsolationSteps = new[] { "Switch off the main breaker" },
                isSafeToCleanRule = new { maxDeEnergizedCurrentAmps = 0.05, maxReadingAgeMinutes = 2, requireNoActiveCriticalAlerts = true }
            }, HttpStatusCode.OK);

        var custom = await GetJsonAsync(_client, url, worker.Token);
        Assert.False(custom["isDefault"]!.GetValue<bool>());
        Assert.False(custom["notifyManager"]!.GetValue<bool>());
        Assert.Equal(["Turn the fryer knob to OFF", "Switch breaker B3 to OFF"],
            custom["shutdownSteps"]!.AsArray().Select(s => s!.GetValue<string>()));
    }

    [Fact]
    public async Task Worker_reads_its_store_incident_guide()
    {
        var (_, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, dni);
        var guide = await GetJsonAsync(_client, "/api/v1/workers/me/safety-guides/electrical-incident", worker.Token);
        Assert.Equal(storeId, guide.Str("storeId"));
        Assert.NotEmpty(guide["sections"]!.AsArray());
    }

    [Fact]
    public async Task Worker_pause_is_refused_during_a_critical_alert_and_follows_the_manager_rules()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var area = await CreateAreaAsync(_client, manager.Token, storeId, "Kitchen");
        var fryer = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Fryer");
        var worker = await WorkerSignInAsync(_client, dni);

        Assert.Equal("INACTIVE", (await GetJsonAsync(_client, "/api/v1/workers/me/panel-pause", worker.Token)).Str("status"));
        await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/panel-pause", worker.Token, new { durationSeconds = 5 },
            HttpStatusCode.BadRequest);

        var started = await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/panel-pause", worker.Token,
            new { durationSeconds = 60 }, HttpStatusCode.OK);
        Assert.Equal("ACTIVE", started.Str("status"));
        Assert.True(started["isInputLocked"]!.GetValue<bool>());
        // The manager sees the same pause.
        Assert.Equal(started.Str("pauseId"), (await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/panel/pause", manager.Token)).Str("pauseId"));

        var ended = await SendJsonAsync(_client, HttpMethod.Delete, "/api/v1/workers/me/panel-pause", worker.Token, null, HttpStatusCode.OK);
        Assert.Equal("ENDED", ended.Str("status"));
        Assert.False(ended["isInputLocked"]!.GetValue<bool>());

        // A critical (smoke) report blocks new pauses, even once acknowledged.
        var alertId = (await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/anomaly-reports", worker.Token,
            new { areaId = area, equipmentId = fryer, category = "SMOKE", description = "Smoke from the fryer" }, HttpStatusCode.Created))
            ["alert"]!.AsObject().Str("id")!;
        var refused = await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/panel-pause", worker.Token,
            new { durationSeconds = 60 }, HttpStatusCode.Conflict);
        Assert.Equal("ACTIVE_CRITICAL_ALERTS", refused.Str("errorCode"));
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/workers/me/alerts/{alertId}/acknowledge", worker.Token, null, HttpStatusCode.OK);
        await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/panel-pause", worker.Token,
            new { durationSeconds = 60 }, HttpStatusCode.Conflict);

        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{alertId}/resolve", manager.Token, new { notes = "Checked" }, HttpStatusCode.OK);
        await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/panel-pause", worker.Token,
            new { durationSeconds = 60 }, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Worker_acknowledges_an_active_alert_which_stays_active_and_is_pushed()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var area = await CreateAreaAsync(_client, manager.Token, storeId, "Kitchen");
        var fryer = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Fryer");
        var worker = await WorkerSignInAsync(_client, dni);

        await using var managerHub = Hub(factory, manager.Token);
        var updates = new Recorder(managerHub, "ReceiveAlertUpdated");
        await managerHub.StartAsync();
        await managerHub.InvokeAsync("JoinStore", storeId);

        var alertId = (await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/anomaly-reports", worker.Token,
            new { areaId = area, equipmentId = fryer, category = "ABNORMAL_NOISE", description = "Rattling fan" }, HttpStatusCode.Created))
            ["alert"]!.AsObject().Str("id")!;

        var acknowledged = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/workers/me/alerts/{alertId}/acknowledge", worker.Token,
            null, HttpStatusCode.OK);
        Assert.Equal("ACKNOWLEDGED", acknowledged.Str("status"));
        Assert.Equal(worker.UserId, acknowledged.Str("acknowledgedByUserId"));
        await updates.WaitFor(a => a.GetProperty("id").GetString() == alertId && a.GetProperty("status").GetString() == "ACKNOWLEDGED");

        // Still active until resolved.
        var active = await GetJsonAsync(_client, "/api/v1/workers/me/alerts/active", worker.Token);
        Assert.Contains(active["items"]!.AsArray(), a => a!.AsObject().Str("id") == alertId);

        // Repeating is harmless.
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/workers/me/alerts/{alertId}/acknowledge", worker.Token, null, HttpStatusCode.OK);

        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{alertId}/resolve", manager.Token, new { notes = "Fan fixed" }, HttpStatusCode.OK);
        var resolved = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/workers/me/alerts/{alertId}/acknowledge", worker.Token,
            null, HttpStatusCode.Conflict);
        Assert.Equal("ALERT_ALREADY_RESOLVED", resolved.Str("errorCode"));
    }

    [Fact]
    public async Task Worker_endpoints_never_reach_another_store_and_managers_are_refused()
    {
        var (_, dni, _) = await ManagerWithWorkerAsync(_client);
        var (otherManager, otherDni, otherStoreId) = await ManagerWithWorkerAsync(_client);
        var otherArea = await CreateAreaAsync(_client, otherManager.Token, otherStoreId, "Kitchen");
        var otherFryer = await CreateEquipmentAsync(_client, otherManager.Token, otherStoreId, otherArea, "Fryer");
        var otherWorker = await WorkerSignInAsync(_client, otherDni);
        var otherAlert = (await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/anomaly-reports", otherWorker.Token,
            new { areaId = otherArea, equipmentId = otherFryer, category = "ABNORMAL_NOISE", description = "Noise" }, HttpStatusCode.Created))
            ["alert"]!.AsObject().Str("id")!;
        var worker = await WorkerSignInAsync(_client, dni);

        await GetJsonAsync(_client, $"/api/v1/workers/me/equipment/{otherFryer}/risk-level", worker.Token, HttpStatusCode.NotFound);
        await GetJsonAsync(_client, $"/api/v1/workers/me/equipment/{otherFryer}/shutdown-protocol", worker.Token, HttpStatusCode.NotFound);
        await GetJsonAsync(_client, $"/api/v1/workers/me/areas/{otherArea}/safety-status", worker.Token, HttpStatusCode.NotFound);
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/workers/me/alerts/{otherAlert}/acknowledge", worker.Token, null,
            HttpStatusCode.NotFound);
        // The other store's alert was not touched.
        var stillOpen = await GetJsonAsync(_client, "/api/v1/workers/me/alerts/active", otherWorker.Token);
        Assert.Equal("OPEN", stillOpen["items"]!.AsArray().Single(a => a!.AsObject().Str("id") == otherAlert)!.AsObject().Str("status"));

        foreach (var url in new[] { $"/api/v1/workers/me/equipment/{otherFryer}/risk-level", "/api/v1/workers/me/panel-pause",
                     "/api/v1/workers/me/safety-guides/electrical-incident" })
            await GetJsonAsync(_client, url, otherManager.Token, HttpStatusCode.Forbidden);
    }

    private async Task SendRawReadingAsync(MonitoredEquipment equipment, DateTime capturedAtUtc, float current)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/devices/me/readings")
        {
            Content = JsonContent.Create(new
            {
                readingId = $"r-{Guid.NewGuid():N}", timestamp = capturedAtUtc, voltage = 220f, current, powerFactor = 0.95f,
                frequency = 60f, leakageCurrentAmps = 0f
            }),
        };
        request.Headers.Add("X-Device-Key", equipment.DeviceKey);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}
