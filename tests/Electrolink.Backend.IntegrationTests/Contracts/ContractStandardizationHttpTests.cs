using System.Net;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.Contracts;

/// <summary>One pagination envelope, one anomaly vocabulary and one threshold field naming across the API.</summary>
[Collection(ApiCollection.Name)]
public sealed class ContractStandardizationHttpTests(ElectroLinkApiFactory factory)
{
    private static readonly string[] EnvelopeKeys = ["items", "page", "pageSize", "totalItems", "totalPages"];
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Every_paginated_list_uses_the_same_envelope_with_totals()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-5), 0.75f);
        var worker = await WorkerSignInAsync(_client, dni);
        await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/shift-handovers", worker.Token, new { notes = "All good" },
            HttpStatusCode.Created);
        var from = Uri.EscapeDataString(DateTime.UtcNow.AddHours(-1).ToString("O"));
        var to = Uri.EscapeDataString(DateTime.UtcNow.AddMinutes(1).ToString("O"));
        var equipmentUrl = $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}";

        var managerLists = new[]
        {
            "/api/v1/stores", $"/api/v1/stores/{storeId}/areas", $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment",
            $"/api/v1/stores/{storeId}/alerts", $"{equipmentUrl}/alerts", $"{equipmentUrl}/measurements?from={from}&to={to}",
            $"/api/v1/stores/{storeId}/shifts/handover", $"/api/v1/stores/{storeId}/shifts/assignments",
            $"/api/v1/stores/{storeId}/compliance/checklists",
            $"/api/v1/stores/{storeId}/compliance/reports", $"/api/v1/stores/{storeId}/equipment/{equipment.EquipmentId}/certificates",
            $"/api/v1/stores/{storeId}/audit-logs", $"/api/v1/stores/{storeId}/report-jobs", "/api/v1/subscriptions/me/payment-history",
        };
        foreach (var url in managerLists) AssertEnvelope(await GetJsonAsync(_client, url, manager.Token), url);
        foreach (var url in new[] { "/api/v1/workers/me/alerts", "/api/v1/workers/me/shift-handovers" })
            AssertEnvelope(await GetJsonAsync(_client, url, worker.Token), url);

        var alerts = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts", manager.Token);
        Assert.Equal((1L, 1), (alerts["totalItems"]!.GetValue<long>(), alerts["totalPages"]!.GetValue<int>()));
        var handovers = await GetJsonAsync(_client, "/api/v1/workers/me/shift-handovers", worker.Token);
        Assert.Equal(1L, handovers["totalItems"]!.GetValue<long>());
    }

    [Fact]
    public async Task Pagination_parameters_are_clamped_and_totals_describe_the_whole_result()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        for (var i = 0; i < 3; i++) await CreateAreaAsync(_client, manager.Token, storeId, $"Area {i}");

        var second = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/areas?page=2&pageSize=2", manager.Token);
        Assert.Equal((2, 2, 3L, 2, 1), (second["page"]!.GetValue<int>(), second["pageSize"]!.GetValue<int>(),
            second["totalItems"]!.GetValue<long>(), second["totalPages"]!.GetValue<int>(), second["items"]!.AsArray().Count));

        // Out-of-range values are clamped, never rejected: page >= 1 and 1 <= pageSize <= 100.
        var clamped = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/areas?page=0&pageSize=1000", manager.Token);
        Assert.Equal((1, 100), (clamped["page"]!.GetValue<int>(), clamped["pageSize"]!.GetValue<int>()));
        var tiny = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts?page=-4&pageSize=0", manager.Token);
        Assert.Equal((1, 1, 0L, 0), (tiny["page"]!.GetValue<int>(), tiny["pageSize"]!.GetValue<int>(), tiny["totalItems"]!.GetValue<long>(),
            tiny["totalPages"]!.GetValue<int>()));

        // Past the last page: empty items, same totals.
        var beyond = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/areas?page=9&pageSize=2", manager.Token);
        Assert.Equal((0, 3L), (beyond["items"]!.AsArray().Count, beyond["totalItems"]!.GetValue<long>()));
    }

    [Fact]
    public async Task Telemetry_grid_status_and_alerts_use_the_same_upper_snake_case_anomaly_code()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-5), 0.75f);
        var equipmentUrl = $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}";
        var from = Uri.EscapeDataString(DateTime.UtcNow.AddHours(-1).ToString("O"));
        var to = Uri.EscapeDataString(DateTime.UtcNow.AddMinutes(1).ToString("O"));

        var history = await GetJsonAsync(_client, $"{equipmentUrl}/measurements?from={from}&to={to}", manager.Token);
        var reading = Assert.Single(history["items"]!.AsArray())!.AsObject();
        var telemetry = await GetJsonAsync(_client, $"{equipmentUrl}/telemetry", manager.Token);
        var grid = (await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/grid-status", manager.Token))["equipment"]!.AsArray()
            .Select(e => e!.AsObject()).Single(e => e.Str("equipmentId") == equipment.EquipmentId);
        var alert = Assert.Single((await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts", manager.Token))["items"]!.AsArray())!.AsObject();

        Assert.Equal("CURRENT_LEAKAGE", reading.Str("detectedAnomalyType"));
        Assert.Equal("CURRENT_LEAKAGE", telemetry["lastMeasurement"]!.AsObject().Str("detectedAnomalyType"));
        Assert.Equal("CURRENT_LEAKAGE", grid["lastReading"]!.AsObject().Str("detectedAnomalyType"));
        Assert.Equal("CURRENT_LEAKAGE", alert.Str("anomalyType"));
        Assert.DoesNotContain("CurrentLeakage", telemetry.ToJsonString());
    }

    [Fact]
    public async Task Device_thresholds_use_the_equipment_threshold_field_names()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        var managerView = await GetJsonAsync(_client,
            $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}/thresholds", manager.Token);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/devices/me/thresholds");
        request.Headers.Add("X-Device-Key", equipment.DeviceKey);
        using var response = await _client.SendAsync(request);
        var device = (await ReadJsonAsync(response, HttpStatusCode.OK))["thresholds"]!.AsObject();

        Assert.Null(device["normalLimit"]);
        Assert.Null(device["alertLimit"]);
        foreach (var field in new[] { "normalLimitAmps", "alertLimitAmps", "nominalVoltage", "maxConsumptionWatts", "maxCurrentAmps",
                     "minPowerFactor", "nominalFrequency", "disconnectionThresholdMin", "warningTemperatureCelsius", "maxTemperatureCelsius" })
            Assert.Equal(managerView[field]!.GetValue<double>(), device[field]!.GetValue<double>(), 4);
    }

    private static void AssertEnvelope(JsonObject body, string url)
    {
        var keys = body.Select(p => p.Key).OrderBy(k => k).ToArray();
        Assert.True(EnvelopeKeys.OrderBy(k => k).SequenceEqual(keys), $"{url}: envelope keys were [{string.Join(", ", keys)}]");
        Assert.IsType<JsonArray>(body["items"]);
        var (pageSize, total, pages) = (body["pageSize"]!.GetValue<int>(), body["totalItems"]!.GetValue<long>(), body["totalPages"]!.GetValue<int>());
        Assert.Equal((int)((total + pageSize - 1) / pageSize), pages);
    }
}
