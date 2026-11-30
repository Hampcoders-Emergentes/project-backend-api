using System.Net;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.Analytics;

/// <summary>An incomplete weekly checklist submission is kept as a draft with its missing fields instead of being rejected.</summary>
[Collection(ApiCollection.Name)]
public sealed class ChecklistDraftHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Incomplete_submission_is_saved_as_draft_and_completing_it_submits()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        var url = $"/api/v1/stores/{storeId}/compliance/checklists";
        var codes = (await GetJsonAsync(_client, $"{url}/template", manager.Token))["items"]!.AsArray()
            .Select(i => i!.AsObject().Str("code")!).ToList();

        var draft = await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new
        {
            inspectorStaffId = "EMP-1", inspectorName = "Ana Quispe", status = "SUBMITTED",
            items = new object[] { new { code = codes[0], result = "PASS" }, new { code = codes[1], result = "FAIL" } }
        }, HttpStatusCode.OK);
        Assert.Equal("DRAFT", draft.Str("status"));
        Assert.True(draft["submissionRequested"]!.GetValue<bool>());
        var missing = draft["missingFields"]!.AsArray().Select(m => m!.GetValue<string>()).ToList();
        Assert.Equal(codes.Skip(2).Append(codes[1] + ".notes"), missing);

        var submitted = await SendJsonAsync(_client, HttpMethod.Post, url, manager.Token, new
        {
            checklistId = draft.Str("id"), inspectorStaffId = "EMP-1", inspectorName = "Ana Quispe", status = "SUBMITTED",
            items = codes.Select((code, i) => i == 1 ? (object)new { code, result = "FAIL", notes = "Label missing on B3" } : new { code, result = "PASS" }).ToArray()
        }, HttpStatusCode.OK);
        Assert.Equal("SUBMITTED", submitted.Str("status"));
        Assert.Empty(submitted["missingFields"]!.AsArray());
        Assert.Equal(draft.Str("id"), submitted.Str("id"));
    }
}
