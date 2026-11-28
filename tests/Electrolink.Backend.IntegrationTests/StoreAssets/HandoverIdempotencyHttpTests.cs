using System.Net;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.StoreAssets;

/// <summary>Mobile retries of a shift handover with the same Idempotency-Key never create a second record.</summary>
[Collection(ApiCollection.Name)]
public sealed class HandoverIdempotencyHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Retry_with_the_same_key_returns_the_first_handover()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, dni);
        var key = Guid.NewGuid().ToString();

        var (firstStatus, first, _) = await Handover(worker.Token, key, "All panels dry");
        var (secondStatus, second, replayed) = await Handover(worker.Token, key, "All panels dry");

        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.OK), (firstStatus, secondStatus));
        Assert.Equal(first.Str("id"), second.Str("id"));
        Assert.True(replayed);
        var listed = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/shifts/handover", manager.Token);
        Assert.Single(listed["items"]!.AsArray());
    }

    [Fact]
    public async Task Same_key_with_different_notes_is_422_and_no_key_creates_each_time()
    {
        var (manager, dni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, dni);
        var key = Guid.NewGuid().ToString();
        await Handover(worker.Token, key, "First notes");

        var (status, body, _) = await Handover(worker.Token, key, "Other notes");
        Assert.Equal((HttpStatusCode)422, status);
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", body.Str("errorCode"));

        await Handover(worker.Token, null, "No key 1");
        await Handover(worker.Token, null, "No key 2");
        var listed = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/shifts/handover", manager.Token);
        Assert.Equal(3, listed["items"]!.AsArray().Count);
    }

    private async Task<(HttpStatusCode Status, JsonObject Body, bool Replayed)> Handover(string token, string? key, string notes)
    {
        using var request = Authorized(HttpMethod.Post, "/api/v1/workers/me/shift-handovers", token, new { notes });
        if (key != null) request.Headers.Add("Idempotency-Key", key);
        using var response = await _client.SendAsync(request);
        var raw = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, JsonNode.Parse(raw)!.AsObject(),
            response.Headers.TryGetValues("Idempotent-Replayed", out var values) && values.Contains("true"));
    }
}
