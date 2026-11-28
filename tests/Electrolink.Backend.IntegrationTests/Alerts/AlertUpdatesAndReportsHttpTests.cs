using System.Net;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.SignalR.Client;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Microsoft.EntityFrameworkCore;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;
using static Electrolink.Backend.IntegrationTests.Infrastructure.TestChannels;

namespace Electrolink.Backend.IntegrationTests.Alerts;

/// <summary>Alert state changes are pushed as ReceiveAlertUpdated; high-hazard staff reports are critical and nothing reported is lost.</summary>
[Collection(ApiCollection.Name)]
public sealed class AlertUpdatesAndReportsHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Acknowledge_repeat_and_resolve_are_pushed_to_manager_and_worker()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, dni);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);

        await using var managerHub = Hub(factory, manager.Token);
        var managerUpdates = new Recorder(managerHub, "ReceiveAlertUpdated");
        var managerNew = new Recorder(managerHub, "ReceiveAlert");
        await managerHub.StartAsync();
        await managerHub.InvokeAsync("JoinStore", storeId);
        await using var workerHub = Hub(factory, worker.Token);
        var workerUpdates = new Recorder(workerHub, "ReceiveAlertUpdated");
        await workerHub.StartAsync();

        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-10), 0.75f);
        var alertId = (await managerNew.WaitFor(_ => true)).GetProperty("id").GetString()!;

        await SendJsonAsync(_client, HttpMethod.Post,
            $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}/alerts/{alertId}/acknowledgement",
            manager.Token, null, HttpStatusCode.OK);
        await managerUpdates.WaitFor(a => a.GetProperty("id").GetString() == alertId && a.GetProperty("status").GetString() == "ACKNOWLEDGED");
        await workerUpdates.WaitFor(a => a.GetProperty("id").GetString() == alertId && a.GetProperty("status").GetString() == "ACKNOWLEDGED");

        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-1), 0.75f);
        await managerUpdates.WaitFor(a => a.GetProperty("id").GetString() == alertId && a.GetProperty("repeatCount").GetInt32() == 1);

        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{alertId}/resolve", manager.Token, new { notes = "Fixed" }, HttpStatusCode.OK);
        await managerUpdates.WaitFor(a => a.GetProperty("id").GetString() == alertId && a.GetProperty("status").GetString() == "RESOLVED");
        await workerUpdates.WaitFor(a => a.GetProperty("id").GetString() == alertId && a.GetProperty("status").GetString() == "RESOLVED");
    }

    [Fact]
    public async Task Smoke_report_is_critical_and_raises_alert_critical_created()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, dni);
        var area = await CreateAreaAsync(_client, manager.Token, storeId, "Kitchen");
        var equipmentId = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Fryer");

        var result = await Report(worker.Token, area, equipmentId, "SMOKE", "Smoke from the fryer panel", HttpStatusCode.Created);
        var alert = result["alert"]!.AsObject();
        Assert.Equal(("CRITICAL", "MANUAL_REPORT"), (alert.Str("severity"), alert.Str("anomalyType")));
        Assert.Contains("CRITICAL", result.Str("confirmation"));
        Assert.Equal(1, await Events("alert.critical.created", equipmentId));
        Assert.Equal(1, await Events("alert.manual.reported", equipmentId));
    }

    [Fact]
    public async Task Attached_reports_are_kept_and_a_high_hazard_one_escalates_the_incident()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, dni);
        var area = await CreateAreaAsync(_client, manager.Token, storeId, "Kitchen");
        var equipmentId = await CreateEquipmentAsync(_client, manager.Token, storeId, area, "Oven");

        var first = (await Report(worker.Token, area, equipmentId, "ABNORMAL_NOISE", "Rattling fan", HttpStatusCode.Created))["alert"]!.AsObject();
        Assert.Equal("NON_CRITICAL", first.Str("severity"));
        Assert.Equal(0, await Events("alert.critical.created", equipmentId));

        var second = await Report(worker.Token, area, equipmentId, "SPARKS", "Sparks behind the oven", HttpStatusCode.OK);
        Assert.True(second["attachedToExistingIncident"]!.GetValue<bool>());
        var escalated = second["alert"]!.AsObject();
        Assert.Equal((first.Str("id"), "CRITICAL"), (escalated.Str("id"), escalated.Str("severity")));
        Assert.Equal(1, await Events("alert.critical.created", equipmentId));

        var third = (await Report(worker.Token, area, equipmentId, "OTHER", "Breaker tripped twice", HttpStatusCode.OK))["alert"]!.AsObject();
        var attached = third["attachedReports"]!.AsArray().Select(r => r!.AsObject()).ToList();
        Assert.Equal(["SPARKS", "OTHER"], attached.Select(r => r.Str("category")));
        Assert.Equal(["Sparks behind the oven", "Breaker tripped twice"], attached.Select(r => r.Str("description")));
        Assert.Equal(dni, attached[0]["reportedBy"]!["workerCode"]!.GetValue<string>());
        Assert.Equal("CRITICAL", third.Str("severity"));
        Assert.Equal(1, await Events("alert.critical.created", equipmentId)); // escalation is announced once
        Assert.Equal(3, await Events("alert.manual.reported", equipmentId));
    }

    private Task<JsonObject> Report(string token, string areaId, string equipmentId, string category, string description, HttpStatusCode expected) =>
        SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/anomaly-reports", token,
            new { areaId, equipmentId, category, description }, expected);

    private Task<int> Events(string eventName, string equipmentId) => factory.QueryDb(async db =>
        (await db.Set<WebhookDelivery>().AsNoTracking().Where(d => d.EventName == eventName).Select(d => d.Payload).ToListAsync())
        .Count(p => p.Contains(equipmentId, StringComparison.Ordinal)));
}
