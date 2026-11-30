using System.Net;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Microsoft.EntityFrameworkCore;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.IAM;

/// <summary>The store audit log records business events (who did what to which target, with before/after values), not raw HTTP calls.</summary>
[Collection(ApiCollection.Name)]
public sealed class DomainAuditLogHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Threshold_update_is_recorded_with_actor_snapshot_target_and_field_changes()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        var url = $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}/thresholds";
        var before = await GetJsonAsync(_client, url, manager.Token);
        var oldMax = before["alertLimitAmps"]!.GetValue<double>();
        var newMax = Math.Round(oldMax + 0.1, 2);
        await SendJsonAsync(_client, HttpMethod.Put, url, manager.Token, new
        {
            nominalVoltage = before["nominalVoltage"]!.GetValue<double>(), maxConsumptionWatts = before["maxConsumptionWatts"]!.GetValue<double>(),
            maxCurrentAmps = before["maxCurrentAmps"]!.GetValue<double>(), minPowerFactor = before["minPowerFactor"]!.GetValue<double>(),
            nominalFrequency = before["nominalFrequency"]!.GetValue<double>(), disconnectionThresholdMin = before["disconnectionThresholdMin"]!.GetValue<int>(),
            normalLimitAmps = before["normalLimitAmps"]!.GetValue<double>(), alertLimitAmps = newMax
        }, HttpStatusCode.OK);

        var entry = await SingleEventAsync(manager.Token, storeId, "THRESHOLD_UPDATED");
        Assert.Equal(("CONFIGURATION", "Manager", "Web", "Equipment", equipment.EquipmentId, "Fryer"),
            (entry.Str("category"), entry.Str("actorRole"), entry.Str("clientChannel"), entry.Str("targetType"), entry.Str("targetId"),
                entry.Str("targetName")));
        Assert.Equal("Ana Quispe", entry.Str("actorName"));
        Assert.Contains("Thresholds updated on Fryer", entry.Str("summary"));
        Assert.Contains("leakage max", entry.Str("summary"));
        var change = entry["changes"]!["alertLimitAmps"]!.AsObject();
        Assert.Equal(oldMax, change["old"]!.GetValue<double>(), 3);
        Assert.Equal(newMax, change["new"]!.GetValue<double>(), 3);
        Assert.Single(entry["changes"]!.AsObject());
    }

    [Fact]
    public async Task Alert_acknowledge_and_resolve_and_worker_panel_pause_are_named_business_events()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        // The pause is refused while a critical alert is active, so it comes first.
        var worker = await WorkerSignInAsync(_client, dni);
        await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/panel-pause", worker.Token, new { durationSeconds = 30 },
            HttpStatusCode.OK);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-5), 0.75f);
        var alertId = Assert.Single((await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts", manager.Token))["items"]!.AsArray())!
            .AsObject().Str("id");
        await SendJsonAsync(_client, HttpMethod.Post,
            $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}/alerts/{alertId}/acknowledgement",
            manager.Token, null, HttpStatusCode.OK);
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{alertId}/resolve", manager.Token, new { notes = "Fixed" }, HttpStatusCode.OK);

        var acknowledged = await SingleEventAsync(manager.Token, storeId, "ALERT_ACKNOWLEDGED");
        Assert.Equal(("ALERTS", "Alert", alertId, "CURRENT_LEAKAGE"),
            (acknowledged.Str("category"), acknowledged.Str("targetType"), acknowledged.Str("targetId"), acknowledged.Str("targetName")));
        Assert.Contains("CURRENT_LEAKAGE alert on Fryer (Kitchen) acknowledged", acknowledged.Str("summary"));
        Assert.Equal(("OPEN", "ACKNOWLEDGED"), (acknowledged["changes"]!["status"]!["old"]!.GetValue<string>(),
            acknowledged["changes"]!["status"]!["new"]!.GetValue<string>()));

        var resolved = await SingleEventAsync(manager.Token, storeId, "ALERT_RESOLVED");
        Assert.Equal("RESOLVED", resolved["changes"]!["status"]!["new"]!.GetValue<string>());

        var paused = await SingleEventAsync(manager.Token, storeId, "PANEL_PAUSED");
        Assert.Equal(("OPERATIONS", "Worker", "Mobile", "Jose Perez", worker.UserId),
            (paused.Str("category"), paused.Str("actorRole"), paused.Str("clientChannel"), paused.Str("actorName"), paused.Str("userId")));
        Assert.Contains("paused for 30 s", paused.Str("summary"));

        // The critical alert ended the pause on its own: recorded as a System event, not attributed to a person.
        var overridden = await SingleEventAsync(manager.Token, storeId, "PANEL_PAUSE_OVERRIDDEN");
        Assert.Equal(("System", "System", alertId), (overridden.Str("actorRole"), overridden.Str("actorName"), overridden.Str("targetId")));
        Assert.Contains(overridden.Str("clientChannel"), new[] { "IoT", "System" });

        var alertsOnly = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/audit-logs?category=ALERTS", manager.Token);
        Assert.All(Items(alertsOnly), e => Assert.Equal("ALERTS", e.Str("category")));
        Assert.True(Items(alertsOnly).Count >= 2);
    }

    [Fact]
    public async Task Worker_creation_is_a_security_event_and_reads_are_hidden_unless_requested()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var created = await SingleEventAsync(manager.Token, storeId, "WORKER_CREATED");
        Assert.Equal(("SECURITY", "Worker", "Jose Perez"), (created.Str("category"), created.Str("targetType"), created.Str("targetName")));

        // Plain reads are recorded only with Audit:IncludeReads; seed some to check the default filter.
        await factory.QueryDb(async db =>
        {
            db.Set<AuditLogEntry>().Add(AuditLogEntry.Record(manager.UserId, storeId, AuditAction.Read, "api/v1/stores/{storeId}/alerts", "GET",
                $"/api/v1/stores/{storeId}/alerts", 200, AuditStatus.Success, "127.0.0.1", DateTime.UtcNow,
                new AuditDetails("RESOURCE_READ", "HTTP_READ", "Read alerts", "Ana Quispe", AuditActorRoles.Manager, "Alert", null, null, null,
                    AuditClientChannels.Web)));
            return await db.SaveChangesAsync();
        });

        var byDefault = Items(await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/audit-logs?pageSize=100", manager.Token));
        Assert.DoesNotContain(byDefault, e => e.Str("category") == "HTTP_READ");
        var withReads = Items(await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/audit-logs?pageSize=100&includeReads=true", manager.Token));
        Assert.Contains(withReads, e => e.Str("category") == "HTTP_READ");
        var onlyReads = Items(await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/audit-logs?category=HTTP_READ", manager.Token));
        Assert.All(onlyReads, e => Assert.Equal("HTTP_READ", e.Str("category")));
        Assert.Equal(withReads.Count - byDefault.Count, onlyReads.Count);

        // Backward-compatible filters still work, and an unknown category is rejected.
        var creates = Items(await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/audit-logs?action=CREATE&status=SUCCESS", manager.Token));
        Assert.All(creates, e => Assert.Equal(("CREATE", "SUCCESS"), (e.Str("action"), e.Str("status"))));
        await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/audit-logs?category=NOISE", manager.Token, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Unauthenticated_calls_are_unauthorized_and_stay_out_of_the_store_log_while_forbidden_ones_are_access_denied()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var (intruder, _, _) = await ManagerWithWorkerAsync(_client);

        using (var anonymous = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/stores/{storeId}/areas") { Content = System.Net.Http.Json.JsonContent.Create(new { name = "X" }) })
            Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(anonymous)).StatusCode);
        using (var bogus = Authorized(HttpMethod.Post, $"/api/v1/stores/{storeId}/areas", "not-a-token", new { name = "X" }))
            Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(bogus)).StatusCode);
        using (var other = Authorized(HttpMethod.Get, $"/api/v1/stores/{storeId}/workers", intruder.Token))
        {
            var status = (await _client.SendAsync(other)).StatusCode;
            Assert.True(status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"Got {status}");
        }

        // The 401s were recorded as UNAUTHORIZED, without a store.
        var unauthorized = await EventuallyAsync(() => factory.QueryDb(db => db.Set<AuditLogEntry>().AsNoTracking()
            .Where(e => e.Path == $"/api/v1/stores/{storeId}/areas" && e.StatusCode == 401).ToListAsync()), rows => rows.Count >= 2);
        Assert.All(unauthorized, e => Assert.Equal(("UNAUTHORIZED", null, "ACCESS_DENIED", "SECURITY"), (e.Status, e.StoreId, e.EventType, e.Category)));

        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/areas", manager.Token, new { name = "Bar" }, HttpStatusCode.Created);
        await SingleEventAsync(manager.Token, storeId, "AREA_CREATED");
        var log = Items(await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/audit-logs?pageSize=100", manager.Token));
        Assert.DoesNotContain(log, e => e["statusCode"]!.GetValue<int>() == 401);
        Assert.DoesNotContain(log, e => e.Str("status") == "FORBIDDEN" && e["statusCode"]!.GetValue<int>() == 401);
        await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/audit-logs?status=UNAUTHORIZED", manager.Token);
    }

    private async Task<JsonObject> SingleEventAsync(string token, string storeId, string eventType)
    {
        var items = await EventuallyAsync(async () => Items(await GetJsonAsync(_client,
            $"/api/v1/stores/{storeId}/audit-logs?eventType={eventType}", token)), rows => rows.Count > 0);
        return Assert.Single(items);
    }

    private static List<JsonObject> Items(JsonObject page) => page["items"]!.AsArray().Select(n => n!.AsObject()).ToList();

    /// <summary>Audit entries are written in the background: poll for up to 10 s.</summary>
    private static async Task<T> EventuallyAsync<T>(Func<Task<T>> read, Func<T, bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var value = await read();
            if (done(value) || DateTime.UtcNow > deadline) return value;
            await Task.Delay(100);
        }
    }
}
