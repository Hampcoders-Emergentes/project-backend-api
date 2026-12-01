using System.Net;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.Alerts;

[Collection(ApiCollection.Name)]
public sealed class ActiveAlertsPagingHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Pages_walk_every_active_alert_once_critical_first_newest_first()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var area = await CreateAreaAsync(_client, manager.Token, storeId, "Kitchen");
        var fryer = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Fryer");
        // 60 critical + 90 non-critical active alerts; groups of 10 share a timestamp so the id tie-break matters. 5 resolved ones.
        var expected = await SeedAsync(manager, fryer, critical: 60, nonCritical: 90, resolved: 5);

        var first = await ActiveAsync(storeId, manager.Token, "?limit=100");
        Assert.Equal(100, first["items"]!.AsArray().Count);
        Assert.True(first["hasMore"]!.GetValue<bool>());
        Assert.Equal(60, first["openCritical"]!.GetValue<int>());
        Assert.Equal(90, first["openNonCritical"]!.GetValue<int>());
        var second = await ActiveAsync(storeId, manager.Token, $"?limit=100&cursor={first.Str("nextCursor")}");
        Assert.Equal(50, second["items"]!.AsArray().Count);
        Assert.False(second["hasMore"]!.GetValue<bool>());
        Assert.Null(second.Str("nextCursor"));
        Assert.Equal(first["latestSequence"]!.GetValue<long>(), second["latestSequence"]!.GetValue<long>());
        Assert.Equal(expected, Ids(first).Concat(Ids(second)).ToList());

        // Small pages give the same walk; no cursor still means the first page of 100.
        var walked = new List<string>();
        string? cursor = null;
        do
        {
            var page = await ActiveAsync(storeId, manager.Token, "?limit=7" + (cursor == null ? "" : $"&cursor={cursor}"));
            Assert.True(page["items"]!.AsArray().Count <= 7);
            walked.AddRange(Ids(page));
            cursor = page.Str("nextCursor");
            Assert.Equal(cursor != null, page["hasMore"]!.GetValue<bool>());
        } while (cursor != null);
        Assert.Equal(expected, walked);
        Assert.Equal(expected.Take(100), Ids(await ActiveAsync(storeId, manager.Token, "")));
    }

    [Fact]
    public async Task Later_pages_keep_the_snapshot_and_changes_carry_what_moved()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var area = await CreateAreaAsync(_client, manager.Token, storeId, "Kitchen");
        var fryer = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Fryer");
        var oven = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Oven");
        var expected = await SeedAsync(manager, fryer, critical: 4, nonCritical: 6, resolved: 0);

        var first = await ActiveAsync(storeId, manager.Token, "?limit=5");
        var snapshot = first["latestSequence"]!.GetValue<long>();
        var resolvedId = Ids(first)[0];
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{resolvedId}/resolve", manager.Token, new { notes = "Done" }, HttpStatusCode.OK);
        var created = (await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/areas/{area}/equipment/{oven}/anomalies",
            manager.Token, new { category = "SMOKE", description = "Smoke from the oven" }, HttpStatusCode.Created))["alert"]!.AsObject().Str("id")!;

        var second = await ActiveAsync(storeId, manager.Token, $"?limit=5&cursor={first.Str("nextCursor")}");
        Assert.Equal(expected.Skip(5), Ids(second));
        Assert.Equal(snapshot, second["latestSequence"]!.GetValue<long>());
        // Live counters already reflect both changes.
        Assert.Equal(4, second["openCritical"]!.GetValue<int>());

        var changes = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts/changes?afterSequence={snapshot}", manager.Token);
        var changed = changes["items"]!.AsArray().Select(a => a!.AsObject()).ToList();
        Assert.Equal("RESOLVED", changed.Single(a => a.Str("id") == resolvedId).Str("status"));
        Assert.Contains(changed, a => a.Str("id") == created);
    }

    [Fact]
    public async Task Invalid_limits_and_foreign_or_broken_cursors_are_refused()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var area = await CreateAreaAsync(_client, manager.Token, storeId, "Kitchen");
        var fryer = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Fryer");
        await SeedAsync(manager, fryer, critical: 1, nonCritical: 2, resolved: 0);

        foreach (var query in new[] { "?limit=0", "?limit=101", "?cursor=%21%21not-a-cursor" })
            Assert.Equal("VALIDATION_FAILED", (await ActiveAsync(storeId, manager.Token, query, HttpStatusCode.BadRequest)).Str("errorCode"));

        var filtered = await ActiveAsync(storeId, manager.Token, $"?equipmentId={fryer}&limit=1");
        Assert.Single(filtered["items"]!.AsArray());
        Assert.Equal(2, Ids(await ActiveAsync(storeId, manager.Token, $"?equipmentId={fryer}&limit=5&cursor={filtered.Str("nextCursor")}")).Count);
        // The same cursor without the equipment filter, or on another store, is refused.
        await ActiveAsync(storeId, manager.Token, $"?limit=1&cursor={filtered.Str("nextCursor")}", HttpStatusCode.BadRequest);
        var (otherManager, _, otherStore) = await ManagerWithWorkerAsync(_client);
        await ActiveAsync(otherStore, otherManager.Token, $"?limit=1&cursor={filtered.Str("nextCursor")}", HttpStatusCode.BadRequest);

        var empty = await ActiveAsync(otherStore, otherManager.Token, "");
        Assert.Empty(empty["items"]!.AsArray());
        Assert.False(empty["hasMore"]!.GetValue<bool>());
        Assert.Null(empty.Str("nextCursor"));
    }

    [Fact]
    public async Task Critical_leakage_flag_covers_the_whole_store_not_only_the_page()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var monitored = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendReadingAsync(_client, monitored, DateTime.UtcNow.AddSeconds(-5), 0.75f); // critical leakage
        // Newer critical alerts sort before the leakage alert, so it is not on the first page of one.
        await SeedAsync(manager, monitored.EquipmentId, critical: 3, nonCritical: 0, resolved: 0, baseTime: DateTime.UtcNow.AddMinutes(1));

        var page = await ActiveAsync(storeId, manager.Token, "?limit=1");
        Assert.NotEqual("CURRENT_LEAKAGE", page["items"]!.AsArray().Single()!.AsObject().Str("anomalyType"));
        Assert.True(page["hasCriticalLeakage"]!.GetValue<bool>());

        var worker = await WorkerSignInAsync(_client, dni);
        var workerPage = await GetJsonAsync(_client, "/api/v1/workers/me/alerts/active?limit=2", worker.Token);
        Assert.Equal(2, workerPage["items"]!.AsArray().Count);
        Assert.True(workerPage["hasCriticalLeakage"]!.GetValue<bool>());
        var rest = await GetJsonAsync(_client, $"/api/v1/workers/me/alerts/active?limit=2&cursor={workerPage.Str("nextCursor")}", worker.Token);
        Assert.Equal(2, rest["items"]!.AsArray().Count);
        Assert.False(rest["hasMore"]!.GetValue<bool>());
        Assert.True(rest["hasCriticalLeakage"]!.GetValue<bool>());
        await GetJsonAsync(_client, "/api/v1/workers/me/alerts/active?limit=0", worker.Token, HttpStatusCode.BadRequest);
    }

    private async Task<JsonObject> ActiveAsync(string storeId, string token, string query, HttpStatusCode expected = HttpStatusCode.OK) =>
        await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts/active{query}", token, expected);

    private static List<string> Ids(JsonObject page) => page["items"]!.AsArray().Select(a => a!.AsObject().Str("id")!).ToList();

    /// <summary>Stores manual alerts directly (the API keeps one open manual incident per equipment) and returns the expected order.</summary>
    private async Task<List<string>> SeedAsync(Session manager, string equipmentId, int critical, int nonCritical, int resolved,
        DateTime? baseTime = null)
    {
        var owner = UserId.From(manager.UserId);
        var start = baseTime ?? DateTime.UtcNow.AddHours(-2);
        var alerts = new List<Alert>();
        for (var i = 0; i < critical + nonCritical + resolved; i++)
        {
            var at = start.AddSeconds(i / 10); // groups of 10 share a timestamp
            var alert = Alert.ReportManually(equipmentId, owner, i < critical ? "SMOKE" : "OTHER", $"Seeded {i}", null, at);
            if (i >= critical + nonCritical) alert.Resolve(owner, null, at.AddSeconds(1));
            alerts.Add(alert);
        }
        await factory.QueryDb(async db =>
        {
            db.Alerts.AddRange(alerts);
            return await db.SaveChangesAsync();
        });
        return alerts.Where(a => a.IsActive)
            .OrderBy(a => a.IsCritical ? 0 : 1).ThenByDescending(a => a.CreatedAtUtc).ThenBy(a => a.Id, StringComparer.Ordinal)
            .Select(a => a.Id).ToList();
    }
}
