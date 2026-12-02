using System.Net;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.Alerts;

/// <summary>A worker hides resolved alerts from their own history; the alert and the manager's view are untouched.</summary>
[Collection(ApiCollection.Name)]
public sealed class WorkerAlertArchiveHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    private static List<string> Ids(System.Text.Json.Nodes.JsonObject page) =>
        page["items"]!.AsArray().Select(i => i!["id"]!.GetValue<string>()).ToList();

    [Fact]
    public async Task Archived_alerts_leave_the_default_history_and_come_back_with_archived_true_or_all()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, dni);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-5), 0.75f);
        var alertId = Ids(await GetJsonAsync(_client, "/api/v1/workers/me/alerts", worker.Token)).Single();
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{alertId}/resolve", manager.Token, new { notes = "Fixed" }, HttpStatusCode.OK);

        var archive = $"/api/v1/workers/me/alerts/{alertId}/archive";
        await SendJsonAsync(_client, HttpMethod.Post, archive, worker.Token, null, HttpStatusCode.OK);
        await SendJsonAsync(_client, HttpMethod.Post, archive, worker.Token, null, HttpStatusCode.OK); // idempotent

        Assert.Empty(Ids(await GetJsonAsync(_client, "/api/v1/workers/me/alerts", worker.Token)));
        Assert.Equal([alertId], Ids(await GetJsonAsync(_client, "/api/v1/workers/me/alerts?archived=true", worker.Token)));
        Assert.Equal([alertId], Ids(await GetJsonAsync(_client, "/api/v1/workers/me/alerts?archived=all", worker.Token)));
        await GetJsonAsync(_client, "/api/v1/workers/me/alerts?archived=maybe", worker.Token, HttpStatusCode.BadRequest);
        // The manager's history is unaffected.
        Assert.Contains(alertId, Ids(await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts", manager.Token)));

        await SendJsonAsync(_client, HttpMethod.Delete, archive, worker.Token, null, HttpStatusCode.OK);
        await SendJsonAsync(_client, HttpMethod.Delete, archive, worker.Token, null, HttpStatusCode.OK); // idempotent
        Assert.Equal([alertId], Ids(await GetJsonAsync(_client, "/api/v1/workers/me/alerts", worker.Token)));
        Assert.Empty(Ids(await GetJsonAsync(_client, "/api/v1/workers/me/alerts?archived=true", worker.Token)));
    }

    [Fact]
    public async Task Active_alerts_cannot_be_archived_and_foreign_or_unknown_alerts_are_404()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, dni);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-5), 0.75f);
        var alertId = Ids(await GetJsonAsync(_client, "/api/v1/workers/me/alerts/active", worker.Token)).Single();

        var conflict = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/workers/me/alerts/{alertId}/archive", worker.Token, null, HttpStatusCode.Conflict);
        Assert.Equal("ALERT_NOT_RESOLVED", conflict.Str("errorCode"));
        Assert.Single(Ids(await GetJsonAsync(_client, "/api/v1/workers/me/alerts/active", worker.Token)));

        await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/alerts/alert-unknown/archive", worker.Token, null, HttpStatusCode.NotFound);

        var (_, otherDni, _) = await ManagerWithWorkerAsync(_client);
        var otherWorker = await WorkerSignInAsync(_client, otherDni);
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/workers/me/alerts/{alertId}/archive", otherWorker.Token, null, HttpStatusCode.NotFound);
    }
}
