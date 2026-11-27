using System.Net;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Microsoft.EntityFrameworkCore;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.Alerts;

/// <summary>
///     A persistent fault produces one alert (repeat detections are folded in during the cooldown), and an acknowledged but
///     unresolved alert keeps counting as active everywhere until it is resolved.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AlertLifecycleHttpTests(ElectroLinkApiFactory factory)
{
    private const string CriticalCreated = "alert.critical.created";
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Persistent_critical_leakage_creates_one_alert_and_one_n8n_event()
    {
        var (token, equipment) = await MonitoredAsync();
        var now = DateTime.UtcNow;

        // Leakage >= 0.60 A every 8 seconds.
        foreach (var secondsAgo in new[] { 24, 16, 8, 1 })
            await SendReadingAsync(_client, equipment, now.AddSeconds(-secondsAgo), 0.75f);

        var active = await ActiveAsync(token, equipment.StoreId);
        var alert = Assert.Single(Items(active));
        Assert.Equal(1, active["openCritical"]!.GetValue<int>());
        Assert.Equal("CURRENT_LEAKAGE", alert.Str("anomalyType"));
        Assert.Equal(3, alert["repeatCount"]!.GetValue<int>());
        Assert.NotNull(alert.Str("lastDetectedAtUtc"));

        Assert.Equal(1, await CriticalEventsFor(equipment.EquipmentId));
    }

    [Fact]
    public async Task A_higher_severity_is_a_new_alert_and_a_resolved_alert_does_not_absorb_new_detections()
    {
        var (token, equipment) = await MonitoredAsync();
        var now = DateTime.UtcNow;

        // Minor leakage (HIGH → NON_CRITICAL), then critical leakage: two different conditions.
        await SendReadingAsync(_client, equipment, now.AddSeconds(-30), 0.30f);
        await SendReadingAsync(_client, equipment, now.AddSeconds(-20), 0.75f);
        var items = Items(await ActiveAsync(token, equipment.StoreId));
        Assert.Equal(2, items.Count);
        var critical = items.Single(a => a.Str("severity") == "CRITICAL");

        // Resolving closes the incident; the next detection opens a fresh alert and a fresh n8n event.
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{critical.Str("id")}/resolve", token,
            new { notes = "Breaker replaced" }, HttpStatusCode.OK);
        await SendReadingAsync(_client, equipment, now.AddSeconds(-10), 0.75f);

        var criticalNow = Items(await ActiveAsync(token, equipment.StoreId)).Where(a => a.Str("severity") == "CRITICAL").ToList();
        var reopened = Assert.Single(criticalNow);
        Assert.NotEqual(critical.Str("id"), reopened.Str("id"));
        Assert.Equal(0, reopened["repeatCount"]!.GetValue<int>());
        Assert.Equal(2, await CriticalEventsFor(equipment.EquipmentId));
    }

    [Fact]
    public async Task Acknowledged_critical_alert_stays_active_for_lists_counters_workers_and_the_panel_pause_guard()
    {
        var (manager, workerDni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, workerDni);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-5), 0.75f);
        var alertId = Assert.Single(Items(await ActiveAsync(manager.Token, storeId))).Str("id");

        var acknowledged = await SendJsonAsync(_client, HttpMethod.Post,
            $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}/alerts/{alertId}/acknowledgement",
            manager.Token, null, HttpStatusCode.OK);
        Assert.Equal("ACKNOWLEDGED", acknowledged.Str("status"));

        // Manager active list and counters.
        var active = await ActiveAsync(manager.Token, storeId);
        var item = Assert.Single(Items(active));
        Assert.Equal(("ACKNOWLEDGED", 1, true),
            (item.Str("status"), active["openCritical"]!.GetValue<int>(), active["hasCriticalLeakage"]!.GetValue<bool>()));

        // Worker active list.
        var workerActive = await GetJsonAsync(_client, "/api/v1/workers/me/alerts/active", worker.Token);
        Assert.Equal(alertId, Assert.Single(Items(workerActive)).Str("id"));
        Assert.True(workerActive["hasCriticalLeakage"]!.GetValue<bool>());

        // Panel pause is still refused.
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/panel/pause", manager.Token,
            new { durationSeconds = 60 }, HttpStatusCode.Conflict);

        // A repeat detection is folded into the acknowledged alert instead of paging again.
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-1), 0.75f);
        var afterRepeat = Assert.Single(Items(await ActiveAsync(manager.Token, storeId)));
        Assert.Equal((alertId, 1), (afterRepeat.Str("id"), afterRepeat["repeatCount"]!.GetValue<int>()));

        // Only resolving releases it.
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{alertId}/resolve", manager.Token, new { notes = "Fixed" },
            HttpStatusCode.OK);
        var afterResolve = await ActiveAsync(manager.Token, storeId);
        Assert.Empty(Items(afterResolve));
        Assert.Equal(0, afterResolve["openCritical"]!.GetValue<int>());
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/panel/pause", manager.Token,
            new { durationSeconds = 60 }, HttpStatusCode.OK);
    }

    private async Task<(string Token, MonitoredEquipment Equipment)> MonitoredAsync()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        return (manager.Token, await MonitoredEquipmentAsync(_client, manager.Token, storeId));
    }

    private Task<JsonObject> ActiveAsync(string token, string storeId) =>
        GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts/active", token);

    private static List<JsonObject> Items(JsonObject active) => active["items"]!.AsArray().Select(n => n!.AsObject()).ToList();

    // Payload is a jsonb column: filter by equipment in memory.
    private Task<int> CriticalEventsFor(string equipmentId) => factory.QueryDb(async db =>
        (await db.Set<WebhookDelivery>().AsNoTracking().Where(d => d.EventName == CriticalCreated).Select(d => d.Payload).ToListAsync())
        .Count(p => p.Contains(equipmentId, StringComparison.Ordinal)));
}
