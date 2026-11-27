using System.Net;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.Profiles;

/// <summary>
///     Regression: PATCH /api/v1/profiles/me/personal-data committed NULL phone, DNI, birth date and address, then returned 500, and every
///     later GET /profiles/me returned 500.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PersonalDataPatchHttpTests(ElectroLinkApiFactory factory)
{
    private const string PatchRoute = "/api/v1/profiles/me/personal-data";
    private readonly HttpClient _client = factory.CreateClient();

    private static readonly string[] ReturnedFields =
        ["firstName", "lastName", "phoneNumber", "dni", "dateOfBirth", "street", "district", "city", "country", "postalCode"];

    [Fact]
    public async Task Patching_only_firstName_keeps_every_other_field()
    {
        var (token, original) = await CompletedProfileAsync();

        var patched = await PatchAsync(token, new { firstName = "  Lucia " }, HttpStatusCode.OK);
        Assert.Equal("Lucia", patched.Str("firstName"));

        var stored = await GetMyProfileAsync(token);
        Assert.Equal("Lucia", stored.Str("firstName"));
        Assert.Equal("Active", stored.Str("status"));
        foreach (var field in ReturnedFields.Where(f => f != "firstName"))
        {
            Assert.Equal(original[field], stored.Str(field));
            Assert.Equal(original[field], patched.Str(field));
        }
    }

    [Fact]
    public async Task Consecutive_partial_patches_accumulate_and_preserve_untouched_fields()
    {
        var (token, original) = await CompletedProfileAsync();

        await PatchAsync(token, new { phoneNumber = "+51911222333" }, HttpStatusCode.OK);
        await PatchAsync(token, new { city = "Arequipa", postalCode = "04001" }, HttpStatusCode.OK);
        await PatchAsync(token, new { lastName = "Mamani" }, HttpStatusCode.OK);

        var stored = await GetMyProfileAsync(token);
        Assert.Equal("Ana", stored.Str("firstName"));
        Assert.Equal("Mamani", stored.Str("lastName"));
        Assert.Equal("+51911222333", stored.Str("phoneNumber"));
        Assert.Equal("Arequipa", stored.Str("city"));
        Assert.Equal("04001", stored.Str("postalCode"));
        Assert.Equal(original["dni"], stored.Str("dni"));
        Assert.Equal(original["dateOfBirth"], stored.Str("dateOfBirth"));
        Assert.Equal(original["street"], stored.Str("street"));
        Assert.Equal(original["district"], stored.Str("district"));
        Assert.Equal(original["country"], stored.Str("country"));
    }

    [Fact]
    public async Task Patching_only_number_is_accepted_and_keeps_the_rest_of_the_address()
    {
        var (token, original) = await CompletedProfileAsync();

        var patched = await PatchAsync(token, new { number = "742" }, HttpStatusCode.OK);

        var stored = await GetMyProfileAsync(token);
        foreach (var field in ReturnedFields)
            Assert.Equal(original[field], stored.Str(field));

        // `number` is never returned by the API, so read the persisted row.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ElectroLinkDbContext>();
        var profileId = ProfileId.From(patched.Str("profileId")!);
        var profile = await db.Set<Profile>().AsNoTracking().SingleAsync(p => p.ProfileId == profileId);
        Assert.Equal("742", profile.PersonalData!.Address.Number);
        Assert.Equal(original["street"], profile.PersonalData.Address.Street);
    }

    [Theory]
    [InlineData("{\"phoneNumber\":\"987654321\"}")]     // not E.164
    [InlineData("{\"firstName\":\"   \"}")]              // blank
    [InlineData("{\"city\":\"\"}")]                      // blank address part
    [InlineData("{\"firstName\":\"Lucia\",\"phoneNumber\":\"abc\"}")] // valid field + invalid field: nothing is applied
    public async Task Invalid_patch_returns_400_and_changes_nothing(string json)
    {
        var (token, original) = await CompletedProfileAsync();

        using var request = new HttpRequestMessage(HttpMethod.Patch, PatchRoute)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new("Bearer", token);
        using var response = await _client.SendAsync(request);
        await ReadJsonAsync(response, HttpStatusCode.BadRequest);

        var stored = await GetMyProfileAsync(token);
        foreach (var field in ReturnedFields)
            Assert.Equal(original[field], stored.Str(field));
    }

    [Fact]
    public async Task Patching_an_incomplete_profile_returns_409()
    {
        var manager = await SignUpManagerAsync(_client);

        await PatchAsync(manager.Token, new { firstName = "Lucia" }, HttpStatusCode.Conflict);

        var stored = await GetMyProfileAsync(manager.Token);
        Assert.Equal("Incomplete", stored.Str("status"));
        Assert.Null(stored.Str("firstName"));
    }

    private async Task<(string Token, Dictionary<string, string> Original)> CompletedProfileAsync()
    {
        var manager = await SignUpManagerAsync(_client);
        var body = CompleteProfileBody(NextDni());
        var token = await CompleteProfileAsync(_client, manager.Token, body);

        // Sanity check: the completed profile returns every field before any PATCH.
        var stored = await GetMyProfileAsync(token);
        foreach (var field in ReturnedFields)
            Assert.Equal(body[field], stored.Str(field));
        return (token, body);
    }

    private async Task<JsonObject> PatchAsync(string token, object body, HttpStatusCode expected)
    {
        using var request = Authorized(HttpMethod.Patch, PatchRoute, token, body);
        using var response = await _client.SendAsync(request);
        return await ReadJsonAsync(response, expected);
    }

    private async Task<JsonObject> GetMyProfileAsync(string token)
    {
        using var request = Authorized(HttpMethod.Get, "/api/v1/profiles/me", token);
        using var response = await _client.SendAsync(request);
        return await ReadJsonAsync(response, HttpStatusCode.OK);
    }
}
