using System.Net;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.StoreAssets;

/// <summary>The mobile app can discover the areas and equipment of the worker's store and report an anomaly with those ids.</summary>
[Collection(ApiCollection.Name)]
public sealed class WorkerStoreLayoutHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Worker_lists_its_store_areas_with_equipment_and_reports_with_those_ids()
    {
        var (manager, workerDni, storeId) = await ManagerWithWorkerAsync(_client);
        var kitchen = await CreateAreaAsync(_client, manager.Token, storeId, "Kitchen");
        var fryer = await CreateEquipmentAsync(_client, manager.Token, storeId, kitchen, "Fryer");
        var oven = await CreateEquipmentAsync(_client, manager.Token, storeId, kitchen, "Oven");
        var storage = await CreateAreaAsync(_client, manager.Token, storeId, "Storage"); // no equipment
        var worker = await WorkerSignInAsync(_client, workerDni);

        var layout = await GetJsonAsync(_client, "/api/v1/workers/me/areas", worker.Token);
        Assert.Equal(storeId, layout.Str("storeId"));
        Assert.False(string.IsNullOrWhiteSpace(layout.Str("storeName")));
        var areas = layout["areas"]!.AsArray().Select(a => a!.AsObject()).ToList();
        Assert.Equal([kitchen, storage], areas.Select(a => a.Str("areaId")));
        Assert.Equal(["Fryer", "Oven"], Equipment(areas[0]).Select(e => e.Str("name")));
        Assert.Equal([fryer, oven], Equipment(areas[0]).Select(e => e.Str("equipmentId")));
        Assert.Empty(Equipment(areas[1]));

        var flat = await GetJsonAsync(_client, "/api/v1/workers/me/equipment", worker.Token);
        var items = flat["items"]!.AsArray().Select(i => i!.AsObject()).ToList();
        Assert.Equal([fryer, oven], items.Select(i => i.Str("equipmentId")));
        Assert.All(items, i => Assert.Equal((kitchen, "Kitchen"), (i.Str("areaId"), i.Str("areaName"))));

        // The ids are exactly what POST /workers/me/anomaly-reports needs.
        var report = await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/workers/me/anomaly-reports", worker.Token,
            new { areaId = items[0].Str("areaId"), equipmentId = items[0].Str("equipmentId"), category = "BURNING_SMELL",
                description = "Smell of burnt plastic near the fryer" }, HttpStatusCode.Created);
        Assert.Equal(fryer, report["alert"]!["equipmentId"]!.GetValue<string>());
    }

    [Fact]
    public async Task Worker_never_sees_another_store_and_managers_are_refused()
    {
        var (_, workerDni, _) = await ManagerWithWorkerAsync(_client);
        var (otherManager, _, otherStoreId) = await ManagerWithWorkerAsync(_client);
        var otherArea = await CreateAreaAsync(_client, otherManager.Token, otherStoreId, "Other kitchen");
        await CreateEquipmentAsync(_client, otherManager.Token, otherStoreId, otherArea, "Other fryer");
        var worker = await WorkerSignInAsync(_client, workerDni);

        var layout = await GetJsonAsync(_client, "/api/v1/workers/me/areas", worker.Token);
        Assert.Empty(layout["areas"]!.AsArray());
        Assert.Empty((await GetJsonAsync(_client, "/api/v1/workers/me/equipment", worker.Token))["items"]!.AsArray());

        await GetJsonAsync(_client, "/api/v1/workers/me/areas", otherManager.Token, HttpStatusCode.Forbidden);
        await GetJsonAsync(_client, "/api/v1/workers/me/equipment", otherManager.Token, HttpStatusCode.Forbidden);
    }

    private static List<JsonObject> Equipment(JsonObject area) => area["equipment"]!.AsArray().Select(e => e!.AsObject()).ToList();
}
