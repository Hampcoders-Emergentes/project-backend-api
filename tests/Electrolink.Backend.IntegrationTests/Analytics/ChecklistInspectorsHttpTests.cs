using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.Analytics;

/// <summary>Saved checklist inspectors: CRUD, default handling and their use by weekly checklists.</summary>
[Collection(ApiCollection.Name)]
public sealed class ChecklistInspectorsHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    private async Task<JsonArray> ListAsync(string storeId, string token)
    {
        using var request = Authorized(HttpMethod.Get, $"/api/v1/stores/{storeId}/compliance/inspectors", token);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsArray();
    }

    private Task<JsonObject> CreateAsync(string storeId, string token, object body, HttpStatusCode expected = HttpStatusCode.Created) =>
        SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/compliance/inspectors", token, body, expected);

    [Fact]
    public async Task First_inspector_is_default_and_marking_another_moves_the_flag()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);

        var first = await CreateAsync(storeId, manager.Token, new { staffCode = "EMP-1", fullName = "Ana Quispe", jobTitle = "Gerente" });
        Assert.True(first["isDefault"]!.GetValue<bool>());
        Assert.StartsWith("inspector-", first.Str("id"));

        var second = await CreateAsync(storeId, manager.Token, new { staffCode = "EMP-2", fullName = "Beto Rojas", isDefault = true });
        Assert.True(second["isDefault"]!.GetValue<bool>());

        var list = await ListAsync(storeId, manager.Token);
        Assert.Equal(["EMP-2", "EMP-1"], list.Select(i => i!["staffCode"]!.GetValue<string>()));
        Assert.Equal([true, false], list.Select(i => i!["isDefault"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Duplicate_staff_code_is_rejected_ignoring_case()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        await CreateAsync(storeId, manager.Token, new { staffCode = "emp-1", fullName = "Ana Quispe" });

        var conflict = await CreateAsync(storeId, manager.Token, new { staffCode = "EMP-1", fullName = "Otra Persona" }, HttpStatusCode.Conflict);

        Assert.Equal("INSPECTOR_ALREADY_REGISTERED", conflict.Str("errorCode"));
    }

    [Fact]
    public async Task Update_and_delete_work_and_unknown_inspector_is_404()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var created = await CreateAsync(storeId, manager.Token, new { staffCode = "EMP-1", fullName = "Ana Quispe" });
        var url = $"/api/v1/stores/{storeId}/compliance/inspectors/{created.Str("id")}";

        var updated = await SendJsonAsync(_client, HttpMethod.Put, url, manager.Token, new { staffCode = "EMP-9", fullName = "Ana Quispe Ruiz", jobTitle = "Jefa de cocina", isDefault = true }, HttpStatusCode.OK);
        Assert.Equal(("EMP-9", "Ana Quispe Ruiz", "Jefa de cocina"), (updated.Str("staffCode"), updated.Str("fullName"), updated.Str("jobTitle")));

        await SendJsonAsync(_client, HttpMethod.Delete, url, manager.Token, null, HttpStatusCode.NoContent);
        Assert.Empty(await ListAsync(storeId, manager.Token));
        await SendJsonAsync(_client, HttpMethod.Put, url, manager.Token, new { staffCode = "EMP-9", fullName = "Ana Quispe Ruiz" }, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Inspectors_of_another_store_are_not_reachable()
    {
        var (owner, _, storeId) = await ManagerWithWorkerAsync(_client);
        var (stranger, _, _) = await ManagerWithWorkerAsync(_client);
        await CreateAsync(storeId, owner.Token, new { staffCode = "EMP-1", fullName = "Ana Quispe" });

        using var request = Authorized(HttpMethod.Get, $"/api/v1/stores/{storeId}/compliance/inspectors", stranger.Token);
        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Checklist_records_a_saved_inspector_and_falls_back_to_the_default()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var url = $"/api/v1/stores/{storeId}/compliance/checklists";
        var ana = await CreateAsync(storeId, manager.Token, new { staffCode = "EMP-1", fullName = "Ana Quispe" });
        var beto = await CreateAsync(storeId, manager.Token, new { staffCode = "EMP-2", fullName = "Beto Rojas" });

        var byId = await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new { inspectorId = beto.Str("id"), items = Array.Empty<object>() }, HttpStatusCode.OK);
        Assert.Equal(("EMP-2", "Beto Rojas"), (byId.Str("inspectorStaffId"), byId.Str("inspectorName")));

        var byDefault = await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new { items = Array.Empty<object>() }, HttpStatusCode.OK);
        Assert.Equal(("EMP-1", "Ana Quispe"), (byDefault.Str("inspectorStaffId"), byDefault.Str("inspectorName")));

        var revised = await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new { checklistId = byId.Str("id"), items = Array.Empty<object>() }, HttpStatusCode.OK);
        Assert.Equal("EMP-2", revised.Str("inspectorStaffId"));
        Assert.NotNull(ana.Str("id"));
    }

    [Fact]
    public async Task Deleting_an_inspector_keeps_the_snapshot_of_past_checklists()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var url = $"/api/v1/stores/{storeId}/compliance/checklists";
        var ana = await CreateAsync(storeId, manager.Token, new { staffCode = "EMP-1", fullName = "Ana Quispe" });
        var checklist = await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new { inspectorId = ana.Str("id"), items = Array.Empty<object>() }, HttpStatusCode.OK);

        await SendJsonAsync(_client, HttpMethod.Delete, $"/api/v1/stores/{storeId}/compliance/inspectors/{ana.Str("id")}", manager.Token, null, HttpStatusCode.NoContent);

        var page = await GetJsonAsync(_client, url, manager.Token);
        var saved = page["items"]!.AsArray().Single(i => i!.AsObject().Str("id") == checklist.Str("id"))!.AsObject();
        Assert.Equal(("EMP-1", "Ana Quispe"), (saved.Str("inspectorStaffId"), saved.Str("inspectorName")));
    }

    [Fact]
    public async Task Checklist_without_any_inspector_or_default_is_rejected_and_mixing_forms_too()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var url = $"/api/v1/stores/{storeId}/compliance/checklists";

        await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new { items = Array.Empty<object>() }, HttpStatusCode.BadRequest);

        var ana = await CreateAsync(storeId, manager.Token, new { staffCode = "EMP-1", fullName = "Ana Quispe" });
        await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token,
            new { inspectorId = ana.Str("id"), inspectorStaffId = "X", inspectorName = "Y Z", items = Array.Empty<object>() }, HttpStatusCode.BadRequest);
        await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new { inspectorStaffId = "X", items = Array.Empty<object>() }, HttpStatusCode.BadRequest);
    }
}
