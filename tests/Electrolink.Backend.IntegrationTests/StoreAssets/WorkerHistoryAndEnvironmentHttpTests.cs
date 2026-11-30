using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.StoreAssets;

/// <summary>Worker mobile history (alerts, shift handovers) and per-area environmental (moisture) status.</summary>
[Collection(ApiCollection.Name)]
public sealed class WorkerHistoryAndEnvironmentHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Worker_reads_the_paginated_alert_history_of_its_store_including_resolved_alerts()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-5), 0.75f);
        var alertId = Assert.Single((await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts", manager.Token))["items"]!.AsArray())!
            .AsObject().Str("id");
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{alertId}/resolve", manager.Token, new { notes = "Fixed" }, HttpStatusCode.OK);
        var worker = await WorkerSignInAsync(_client, dni);

        var history = await GetJsonAsync(_client, "/api/v1/workers/me/alerts?pageSize=5", worker.Token);
        Assert.Equal((1L, 1, 5), (history["totalItems"]!.GetValue<long>(), history["totalPages"]!.GetValue<int>(), history["pageSize"]!.GetValue<int>()));
        var alert = Assert.Single(history["items"]!.AsArray())!.AsObject();
        Assert.Equal((alertId, "RESOLVED", "CURRENT_LEAKAGE"), (alert.Str("id"), alert.Str("status"), alert.Str("anomalyType")));
        // The active list no longer shows it; the history does.
        Assert.Empty((await GetJsonAsync(_client, "/api/v1/workers/me/alerts/active", worker.Token))["items"]!.AsArray());

        var open = await GetJsonAsync(_client, "/api/v1/workers/me/alerts?status=OPEN", worker.Token);
        Assert.Equal(0L, open["totalItems"]!.GetValue<long>());
        await GetJsonAsync(_client, "/api/v1/workers/me/alerts?status=MAYBE", worker.Token, HttpStatusCode.BadRequest);

        // Another store's worker sees nothing of this store; managers cannot use the worker route.
        var (_, otherDni, _) = await ManagerWithWorkerAsync(_client);
        var otherWorker = await WorkerSignInAsync(_client, otherDni);
        Assert.Equal(0L, (await GetJsonAsync(_client, "/api/v1/workers/me/alerts", otherWorker.Token))["totalItems"]!.GetValue<long>());
        using var asManager = Authorized(HttpMethod.Get, "/api/v1/workers/me/alerts", manager.Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(asManager)).StatusCode);
    }

    [Fact]
    public async Task Worker_reads_back_the_shift_handovers_of_its_store_newest_first()
    {
        var (_, dni, _) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, dni);
        foreach (var notes in new[] { "First shift", "Second shift", "Third shift" })
            await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/shift-handovers", worker.Token, new { notes }, HttpStatusCode.Created);

        var page = await GetJsonAsync(_client, "/api/v1/workers/me/shift-handovers?pageSize=2", worker.Token);
        Assert.Equal((3L, 2), (page["totalItems"]!.GetValue<long>(), page["totalPages"]!.GetValue<int>()));
        var items = page["items"]!.AsArray().Select(i => i!.AsObject()).ToList();
        Assert.Equal(2, items.Count);
        Assert.Contains("Third shift", items[0].ToJsonString());
        var last = await GetJsonAsync(_client, "/api/v1/workers/me/shift-handovers?page=2&pageSize=2", worker.Token);
        Assert.Contains("First shift", Assert.Single(last["items"]!.AsArray())!.ToJsonString());
    }

    [Fact]
    public async Task Area_environment_reports_wet_surfaces_high_humidity_and_unmonitored_areas()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        var dryArea = await CreateAreaAsync(_client, manager.Token, storeId, "Storage");
        await CreateEquipmentAsync(_client, manager.Token, storeId, dryArea, "Freezer");
        var worker = await WorkerSignInAsync(_client, dni);
        var url = $"/api/v1/workers/me/areas/{equipment.AreaId}/environment";

        // Sensor linked but silent: unmonitored, advise caution.
        var silent = await GetJsonAsync(_client, url, worker.Token);
        Assert.Equal(("UNMONITORED", false), (silent.Str("status"), silent["isMonitored"]!.GetValue<bool>()));
        Assert.Contains("caution", silent.Str("recommendation"));

        await SendEnvironmentReadingAsync(equipment, 70f, false);
        var normal = await GetJsonAsync(_client, url, worker.Token);
        Assert.Equal(("NORMAL", true, 70.0), (normal.Str("status"), normal["isMonitored"]!.GetValue<bool>(),
            normal["maxRelativeHumidityPercent"]!.GetValue<double>()));

        await SendEnvironmentReadingAsync(equipment, 85f, false);
        Assert.Equal("WARNING", (await GetJsonAsync(_client, url, worker.Token)).Str("status"));

        await SendEnvironmentReadingAsync(equipment, 60f, true);
        var wet = await GetJsonAsync(_client, url, worker.Token);
        Assert.Equal(("HAZARD", true, true), (wet.Str("status"), wet["avoidElectricalContact"]!.GetValue<bool>(),
            wet["surfaceMoistureDetected"]!.GetValue<bool>()));
        var sensor = Assert.Single(wet["sensors"]!.AsArray())!.AsObject();
        Assert.Equal((equipment.EquipmentId, "HAZARD"), (sensor.Str("equipmentId"), sensor.Str("status")));
        Assert.Equal((80.0, 90.0), (wet["warningHumidityPercent"]!.GetValue<double>(), wet["severeHumidityPercent"]!.GetValue<double>()));

        var noSensor = await GetJsonAsync(_client, $"/api/v1/workers/me/areas/{dryArea}/environment", worker.Token);
        Assert.Equal("UNMONITORED", noSensor.Str("status"));
        var freezer = Assert.Single(noSensor["sensors"]!.AsArray())!.AsObject();
        Assert.Equal("UNMONITORED", freezer.Str("status"));
        Assert.Contains("No sensor", freezer.Str("reason"));

        var (otherManager, _, otherStore) = await ManagerWithWorkerAsync(_client);
        var foreignArea = await CreateAreaAsync(_client, otherManager.Token, otherStore, "Foreign");
        await GetJsonAsync(_client, $"/api/v1/workers/me/areas/{foreignArea}/environment", worker.Token, HttpStatusCode.NotFound);
    }

    private async Task SendEnvironmentReadingAsync(MonitoredEquipment equipment, float humidity, bool wetSurface)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/devices/me/readings")
        {
            Content = JsonContent.Create(new
            {
                readingId = $"r-{Guid.NewGuid():N}", timestamp = DateTime.UtcNow.AddSeconds(-2), voltage = 220f, current = 5f, powerFactor = 0.95f,
                frequency = 60f, leakageCurrentAmps = 0f, relativeHumidityPercent = humidity, panelSurfaceMoistureDetected = wetSurface
            }),
        };
        request.Headers.Add("X-Device-Key", equipment.DeviceKey);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}
