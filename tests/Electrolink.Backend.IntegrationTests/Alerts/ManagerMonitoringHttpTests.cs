using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Application;
using Hampcoders.Electrolink.API.EnergyMaintenance.Application;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Microsoft.Extensions.DependencyInjection;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.Alerts;

/// <summary>
///     Manager monitoring: temperature telemetry and limits, default-threshold flags, per-channel delivery status, the
///     connection-lost and unusual-consumption rules and manual on-duty attribution.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ManagerMonitoringHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Temperature_is_optional_shown_in_grid_status_and_raises_alerts_flagged_with_default_thresholds()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        var thresholdsUrl = $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}/thresholds";

        var defaults = await GetJsonAsync(_client, thresholdsUrl, manager.Token);
        Assert.True(defaults["isDefault"]!.GetValue<bool>());
        Assert.Equal(60f, defaults["warningTemperatureCelsius"]!.GetValue<float>());
        Assert.Equal(80f, defaults["maxTemperatureCelsius"]!.GetValue<float>());

        // A payload without temperature keeps working.
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-30), 0f);
        Assert.Null(GridRow(await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/grid-status", manager.Token), equipment.EquipmentId)["temperatureCelsius"]);

        // 85 °C with default limits: critical HIGH_TEMPERATURE, flagged as evaluated with default thresholds.
        await SendTemperatureReadingAsync(equipment, DateTime.UtcNow.AddSeconds(-20), 85f);
        var grid = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/grid-status", manager.Token);
        Assert.Equal(85f, GridRow(grid, equipment.EquipmentId)["temperatureCelsius"]!.GetValue<float>());
        Assert.Equal("CRITICAL_RISK", GridRow(grid, equipment.EquipmentId).Str("riskLevel"));
        var critical = (await ActiveAlerts(manager.Token, storeId)).Single(a => a.Str("anomalyType") == "HIGH_TEMPERATURE");
        Assert.Equal("CRITICAL", critical.Str("severity"));
        Assert.True(critical["usesDefaultThresholds"]!.GetValue<bool>());

        // Manager limits (temperature optional on PUT): isDefault turns false and later alerts are not flagged.
        var saved = await SendJsonAsync(_client, HttpMethod.Put, thresholdsUrl, manager.Token, new
        {
            nominalVoltage = 220, maxConsumptionWatts = 5000, maxCurrentAmps = 20, minPowerFactor = 0.85, nominalFrequency = 60,
            disconnectionThresholdMin = 10, normalLimitAmps = 0.2, alertLimitAmps = 0.6, warningTemperatureCelsius = 90, maxTemperatureCelsius = 120
        }, HttpStatusCode.OK);
        Assert.False(saved["isDefault"]!.GetValue<bool>());
        Assert.NotNull(saved["customizedAtUtc"]);

        await SendTemperatureReadingAsync(equipment, DateTime.UtcNow.AddSeconds(-10), 95f);
        var warning = (await ActiveAlerts(manager.Token, storeId))
            .Single(a => a.Str("anomalyType") == "HIGH_TEMPERATURE" && a.Str("severity") == "NON_CRITICAL");
        Assert.False(warning["usesDefaultThresholds"]!.GetValue<bool>());

        // Omitting temperature limits keeps the stored ones.
        var kept = await SendJsonAsync(_client, HttpMethod.Put, thresholdsUrl, manager.Token, new
        {
            nominalVoltage = 220, maxConsumptionWatts = 5000, maxCurrentAmps = 20, minPowerFactor = 0.85, nominalFrequency = 60,
            disconnectionThresholdMin = 10, normalLimitAmps = 0.2, alertLimitAmps = 0.6
        }, HttpStatusCode.OK);
        Assert.Equal(120f, kept["maxTemperatureCelsius"]!.GetValue<float>());
    }

    [Fact]
    public async Task Alert_deliveries_list_every_channel_with_its_status()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var (otherManager, _, _) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-5), 0.75f);
        var alertId = (await ActiveAlerts(manager.Token, storeId)).Single(a => a.Str("anomalyType") == "CURRENT_LEAKAGE").Str("id")!;

        var deliveries = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts/{alertId}/deliveries", manager.Token);
        Assert.Equal(alertId, deliveries.Str("alertId"));
        var channels = deliveries["channels"]!.AsArray().Select(c => c!.AsObject()).ToList();
        Assert.Equal(("DASHBOARD_PUSH", "SENT"), (channels[0].Str("channel"), channels[0].Str("status")));
        var n8n = channels.Single(c => c.Str("channel") == "N8N");
        Assert.Equal("alert.critical.created", n8n.Str("event"));
        Assert.Contains(n8n.Str("status"), new[] { "PENDING", "SENT", "FAILED" });
        Assert.All(channels, c => Assert.Contains(c.Str("status"), new[] { "SENT", "PENDING", "STANDBY", "FAILED", "SKIPPED_UNCONFIGURED" }));

        await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts/{alertId}/deliveries", otherManager.Token, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Silent_sensor_raises_one_connection_lost_alert_per_silence()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendJsonAsync(_client, HttpMethod.Put,
            $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}/thresholds", manager.Token, new
            {
                nominalVoltage = 220, maxConsumptionWatts = 5000, maxCurrentAmps = 20, minPowerFactor = 0.85, nominalFrequency = 60,
                disconnectionThresholdMin = 1, normalLimitAmps = 0.2, alertLimitAmps = 0.6
            }, HttpStatusCode.OK);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddMinutes(-3), 0f);

        await RunConnectionLossSweep();
        await RunConnectionLossSweep();
        var lost = (await ActiveAlerts(manager.Token, storeId)).Where(a => a.Str("anomalyType") == "CONNECTION_LOST").ToList();
        var alert = Assert.Single(lost);
        Assert.Equal(equipment.EquipmentId, alert.Str("equipmentId"));
        Assert.Equal("NON_CRITICAL", alert.Str("severity"));
        Assert.False(alert["usesDefaultThresholds"]!.GetValue<bool>());

        // Reporting again ends the silence: the sweep raises nothing new.
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-1), 0f);
        await RunConnectionLossSweep();
        Assert.Single(await ActiveAlerts(manager.Token, storeId), a => a.Str("anomalyType") == "CONNECTION_LOST");
    }

    [Fact]
    public async Task Consumption_outside_opening_hours_raises_one_unusual_consumption_alert()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        var hours = await SendJsonAsync(_client, HttpMethod.Put, $"/api/v1/stores/{storeId}/analytics/opening-hours", manager.Token,
            new { days = new[] { new { dayOfWeek = "MONDAY", openTime = "09:00", closeTime = "10:00" } } }, HttpStatusCode.OK);
        // Open only one hour on a day that is not today in the store's time zone: now is outside opening hours.
        var localToday = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(hours.Str("timeZone")!)).DayOfWeek;
        var closedDay = ((DayOfWeek)(((int)localToday + 3) % 7)).ToString().ToUpperInvariant();
        await SendJsonAsync(_client, HttpMethod.Put, $"/api/v1/stores/{storeId}/analytics/opening-hours", manager.Token,
            new { days = new[] { new { dayOfWeek = closedDay, openTime = "09:00", closeTime = "10:00" } } }, HttpStatusCode.OK);

        // 220 V x 5 A x 0.95 = 1.05 kW, well above the 0.3 kW standby threshold.
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-90), 0f);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-30), 0f);

        await RunEnergyEvaluation(manager.UserId, storeId);
        await RunEnergyEvaluation(manager.UserId, storeId);
        var unusual = Assert.Single(await ActiveAlerts(manager.Token, storeId), a => a.Str("anomalyType") == "UNUSUAL_CONSUMPTION");
        Assert.Equal(equipment.EquipmentId, unusual.Str("equipmentId"));
        Assert.Equal("NON_CRITICAL", unusual.Str("severity"));
    }

    [Fact]
    public async Task Manager_completes_the_on_duty_worker_of_an_alert()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var (otherManager, _, _) = await ManagerWithWorkerAsync(_client);
        var area = await CreateAreaAsync(_client, manager.Token, storeId, "Kitchen");
        var fryer = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Fryer");
        var report = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/areas/{area}/equipment/{fryer}/anomalies",
            manager.Token, new { category = "ABNORMAL_NOISE", description = "Rattling fan" }, HttpStatusCode.Created);
        var alert = report["alert"]!.AsObject();
        Assert.Null(alert["onDutyWorker"]);
        var url = $"/api/v1/stores/{storeId}/alerts/{alert.Str("id")}/on-duty-worker";

        var workerId = (await GetJsonArrayAsync($"/api/v1/stores/{storeId}/workers", manager.Token)).Single().Str("workerId")!;
        var byAccount = await SendJsonAsync(_client, HttpMethod.Put, url, manager.Token, new { workerId }, HttpStatusCode.OK);
        Assert.Equal((dni, "Jose Perez"), (byAccount["onDutyWorker"]!.AsObject().Str("workerCode"), byAccount["onDutyWorker"]!.AsObject().Str("workerName")));
        Assert.Equal(manager.UserId, byAccount.Str("onDutyAssignedByUserId"));

        var shift = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/shifts/assignments", manager.Token, new
        {
            workerCode = "EMP-7", workerName = "Rosa Diaz", role = "OPERATIONAL_STAFF",
            startsAt = DateTimeOffset.UtcNow.AddHours(-2), endsAt = DateTimeOffset.UtcNow.AddHours(2)
        }, HttpStatusCode.Created);
        var byShift = await SendJsonAsync(_client, HttpMethod.Put, url, manager.Token, new { shiftId = shift.Str("id") }, HttpStatusCode.OK);
        Assert.Equal("EMP-7", byShift["onDutyWorker"]!.AsObject().Str("workerCode"));
        Assert.Equal(shift.Str("id"), byShift.Str("onDutyShiftId"));

        var manual = await SendJsonAsync(_client, HttpMethod.Put, url, manager.Token, new { workerCode = "EMP-9", workerName = "Luis Rojas" },
            HttpStatusCode.OK);
        Assert.Equal("Luis Rojas", manual["onDutyWorker"]!.AsObject().Str("workerName"));

        await SendJsonAsync(_client, HttpMethod.Put, url, manager.Token, new { workerId, shiftId = shift.Str("id") }, HttpStatusCode.BadRequest);
        await SendJsonAsync(_client, HttpMethod.Put, url, manager.Token, new { workerId = "us-unknown" }, HttpStatusCode.BadRequest);
        await SendJsonAsync(_client, HttpMethod.Put, url, otherManager.Token, new { workerCode = "X", workerName = "Y" }, HttpStatusCode.NotFound);
    }

    private async Task RunConnectionLossSweep()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ConnectionLossMonitor>().Run(DateTime.UtcNow, CancellationToken.None);
    }

    private async Task RunEnergyEvaluation(string ownerId, string storeId)
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<EnergyEvaluationService>()
            .EvaluateStore(new StoreOwnership(storeId, "Store", UserId.From(ownerId)), DateTime.UtcNow, CancellationToken.None);
    }

    private async Task<List<JsonObject>> ActiveAlerts(string token, string storeId) =>
        (await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts/active", token))["items"]!.AsArray().Select(a => a!.AsObject()).ToList();

    private static JsonObject GridRow(JsonObject grid, string equipmentId) =>
        grid["equipment"]!.AsArray().Select(e => e!.AsObject()).Single(e => e.Str("equipmentId") == equipmentId);

    private async Task<List<JsonObject>> GetJsonArrayAsync(string url, string token)
    {
        using var request = Authorized(HttpMethod.Get, url, token);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsArray().Select(n => n!.AsObject()).ToList();
    }

    private async Task SendTemperatureReadingAsync(MonitoredEquipment equipment, DateTime capturedAtUtc, float temperatureCelsius)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/devices/me/readings")
        {
            Content = JsonContent.Create(new
            {
                readingId = $"r-{Guid.NewGuid():N}", timestamp = capturedAtUtc, voltage = 220f, current = 5f, powerFactor = 0.95f,
                frequency = 60f, leakageCurrentAmps = 0f, temperatureCelsius
            }),
        };
        request.Headers.Add("X-Device-Key", equipment.DeviceKey);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }
}
