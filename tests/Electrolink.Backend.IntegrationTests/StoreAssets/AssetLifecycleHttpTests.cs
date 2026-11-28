using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;
using static Electrolink.Backend.IntegrationTests.Infrastructure.TestChannels;

namespace Electrolink.Backend.IntegrationTests.StoreAssets;

/// <summary>Sensors can be unbound and replaced; stores, areas, equipment, workers and technicians can be renamed and safely deleted.</summary>
[Collection(ApiCollection.Name)]
public sealed class AssetLifecycleHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Sensor_can_be_unbound_and_replaced()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        var bindingUrl = $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}/device-binding";
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-5), 0.05f);

        await SendJsonAsync(_client, HttpMethod.Delete, bindingUrl, manager.Token, null, HttpStatusCode.NoContent);
        var again = await SendJsonAsync(_client, HttpMethod.Delete, bindingUrl, manager.Token, null, HttpStatusCode.Conflict);
        Assert.Equal("SENSOR_NOT_BOUND", again.Str("errorCode"));

        // The old sensor is no longer linked; a new one can be bound to the same equipment.
        using (var orphan = await PostReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-1).ToString("O"), 0.05f))
            Assert.Equal(HttpStatusCode.Conflict, orphan.StatusCode);
        var replacement = await RegisterAndBind(manager.Token, storeId, equipment);
        await SendReadingAsync(_client, replacement, DateTime.UtcNow.AddSeconds(-1), 0.05f);
    }

    [Fact]
    public async Task Equipment_delete_is_guarded_by_critical_alerts_and_bound_sensor()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        var equipmentUrl = $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}";
        var areaUrl = $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}";

        var renamed = await SendJsonAsync(_client, HttpMethod.Patch, equipmentUrl, manager.Token, new { name = "Fryer 2" }, HttpStatusCode.OK);
        Assert.Equal("Fryer 2", renamed.Str("name"));

        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-2), 0.75f);
        Assert.Equal("ACTIVE_CRITICAL_ALERTS", (await SendJsonAsync(_client, HttpMethod.Delete, equipmentUrl, manager.Token, null,
            HttpStatusCode.Conflict)).Str("errorCode"));

        var alertId = (await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts/active", manager.Token))["items"]![0]!["id"]!.GetValue<string>();
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{alertId}/resolve", manager.Token, new { notes = "ok" }, HttpStatusCode.OK);
        Assert.Equal("SENSOR_BOUND", (await SendJsonAsync(_client, HttpMethod.Delete, equipmentUrl, manager.Token, null,
            HttpStatusCode.Conflict)).Str("errorCode"));
        Assert.Equal("HAS_DEPENDENTS", (await SendJsonAsync(_client, HttpMethod.Delete, areaUrl, manager.Token, null,
            HttpStatusCode.Conflict)).Str("errorCode"));

        await SendJsonAsync(_client, HttpMethod.Delete, equipmentUrl + "/device-binding", manager.Token, null, HttpStatusCode.NoContent);
        await SendJsonAsync(_client, HttpMethod.Delete, equipmentUrl, manager.Token, null, HttpStatusCode.NoContent);
        await GetJsonAsync(_client, equipmentUrl, manager.Token, HttpStatusCode.NotFound);

        var area = await SendJsonAsync(_client, HttpMethod.Patch, areaUrl, manager.Token, new { name = "Back kitchen" }, HttpStatusCode.OK);
        Assert.Equal("Back kitchen", area.Str("name"));
        await SendJsonAsync(_client, HttpMethod.Delete, areaUrl, manager.Token, null, HttpStatusCode.NoContent);
        await GetJsonAsync(_client, areaUrl, manager.Token, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Store_can_be_renamed_and_deleted_once_empty()
    {
        var manager = await SignUpManagerAsync(_client);
        var token = await CompleteProfileAsync(_client, manager.Token, CompleteProfileBody(NextDni()));
        var storeId = (await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/stores", token, new { name = "Old name", address = "Av. 1" },
            HttpStatusCode.Created)).Str("id")!;

        var renamed = await SendJsonAsync(_client, HttpMethod.Patch, $"/api/v1/stores/{storeId}", token, new { name = "New name" }, HttpStatusCode.OK);
        Assert.Equal(("New name", "Av. 1"), (renamed.Str("name"), renamed.Str("address")));

        var areaId = await CreateAreaAsync(_client, token, storeId, "Kitchen");
        Assert.Equal("HAS_DEPENDENTS", (await SendJsonAsync(_client, HttpMethod.Delete, $"/api/v1/stores/{storeId}", token, null,
            HttpStatusCode.Conflict)).Str("errorCode"));
        await SendJsonAsync(_client, HttpMethod.Delete, $"/api/v1/stores/{storeId}/areas/{areaId}", token, null, HttpStatusCode.NoContent);
        await SendJsonAsync(_client, HttpMethod.Delete, $"/api/v1/stores/{storeId}", token, null, HttpStatusCode.NoContent);
        await GetJsonAsync(_client, $"/api/v1/stores/{storeId}", token, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Worker_can_be_renamed_and_deleted_and_its_DNI_reused()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var workerId = (await ListWorkers(manager.Token, storeId)).Single()!["workerId"]!.GetValue<string>();

        var renamed = await SendJsonAsync(_client, HttpMethod.Patch, $"/api/v1/stores/{storeId}/workers/{workerId}", manager.Token,
            new { fullName = "José Pérez Ruiz" }, HttpStatusCode.OK);
        Assert.Equal("José Pérez Ruiz", renamed.Str("fullName"));

        var session = await WorkerSignInAsync(_client, dni);
        await SendJsonAsync(_client, HttpMethod.Delete, $"/api/v1/stores/{storeId}/workers/{workerId}", manager.Token, null, HttpStatusCode.NoContent);
        Assert.Empty(await ListWorkers(manager.Token, storeId));
        using (var signIn = await _client.PostAsJsonAsync("/api/v1/auth/worker/sign-in", new { dni, pin = WorkerPin }))
            Assert.Equal(HttpStatusCode.Unauthorized, signIn.StatusCode);
        await GetJsonAsync(_client, "/api/v1/workers/me", session.Token, HttpStatusCode.Unauthorized);

        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/workers", manager.Token,
            new { dni, fullName = "Jose Perez", pin = WorkerPin }, HttpStatusCode.Created);
    }

    [Fact]
    public async Task Technician_delete_is_refused_while_assigned_to_an_unresolved_alert()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var equipment = await MonitoredEquipmentAsync(_client, manager.Token, storeId);
        var technicianId = (await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/technicians", manager.Token,
            new { fullName = "Luis Rojas", specialty = "ELECTRICAL", phone = "+51999888777" }, HttpStatusCode.Created)).Str("id")!;
        await SendReadingAsync(_client, equipment, DateTime.UtcNow.AddSeconds(-2), 0.75f);
        var alertId = (await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/alerts/active", manager.Token))["items"]![0]!["id"]!.GetValue<string>();
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{alertId}/assign", manager.Token, new { technicianId }, HttpStatusCode.OK);

        var refused = await SendJsonAsync(_client, HttpMethod.Delete, $"/api/v1/stores/{storeId}/technicians/{technicianId}", manager.Token, null,
            HttpStatusCode.Conflict);
        Assert.Equal("TECHNICIAN_ASSIGNED", refused.Str("errorCode"));

        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/alerts/{alertId}/resolve", manager.Token, new { notes = "done" }, HttpStatusCode.OK);
        await SendJsonAsync(_client, HttpMethod.Delete, $"/api/v1/stores/{storeId}/technicians/{technicianId}", manager.Token, null, HttpStatusCode.NoContent);
    }

    private async Task<JsonArray> ListWorkers(string token, string storeId)
    {
        using var response = await _client.SendAsync(Authorized(HttpMethod.Get, $"/api/v1/stores/{storeId}/workers", token));
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsArray();
    }

    private async Task<MonitoredEquipment> RegisterAndBind(string token, string storeId, MonitoredEquipment equipment)
    {
        var credential = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/devices", token,
            new { serialNumber = $"ESP32-{Guid.NewGuid():N}"[..24], firmwareVersion = "1.0.1" }, HttpStatusCode.Created);
        await SendJsonAsync(_client, HttpMethod.Post,
            $"/api/v1/stores/{storeId}/areas/{equipment.AreaId}/equipment/{equipment.EquipmentId}/device-binding", token,
            new { deviceId = credential["device"]!["id"]!.GetValue<string>() }, HttpStatusCode.Created);
        return equipment with { DeviceKey = credential["deviceKey"]!.GetValue<string>() };
    }
}
