using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.IAM;

/// <summary>Regression: POST /api/v1/auth/refresh returned 500 for every request ([property: Required] on a record parameter).</summary>
[Collection(ApiCollection.Name)]
public sealed class AuthRefreshHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Theory]
    [InlineData("/api/v1/auth/refresh")]
    [InlineData("/api/v1/authentication/refresh")]
    public async Task Manager_refresh_returns_a_new_token_pair_that_works(string route)
    {
        var manager = await SignUpManagerAsync(_client);

        var body = await ReadJsonAsync(
            await _client.PostAsJsonAsync(route, new { refreshToken = manager.RefreshToken }), HttpStatusCode.OK);

        Assert.Equal(manager.UserId, body.Str("userId"));
        var token = body.Str("token");
        var refreshToken = body.Str("refreshToken");
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.False(string.IsNullOrWhiteSpace(refreshToken));
        Assert.NotEqual(manager.RefreshToken, refreshToken);

        // The new access token is accepted on a manager endpoint.
        using var request = Authorized(HttpMethod.Get, "/api/v1/profiles/me", token!);
        using var profile = await _client.SendAsync(request);
        Assert.Equal(manager.UserId, (await ReadJsonAsync(profile, HttpStatusCode.OK)).Str("userId"));

        // And the rotated refresh token can be used in turn.
        await ReadJsonAsync(await _client.PostAsJsonAsync(route, new { refreshToken }), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Worker_refresh_returns_a_new_store_scoped_token_pair_that_works()
    {
        var (_, workerDni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, workerDni);

        var body = await ReadJsonAsync(
            await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = worker.RefreshToken }), HttpStatusCode.OK);

        Assert.Equal(worker.UserId, body.Str("userId"));
        Assert.Equal($"worker-{workerDni}@workers.electrolink.invalid", body.Str("email"));
        var token = body.Str("token")!;
        var refreshToken = body.Str("refreshToken");
        Assert.False(string.IsNullOrWhiteSpace(refreshToken));
        Assert.NotEqual(worker.RefreshToken, refreshToken);

        var claims = new JwtSecurityTokenHandler().ReadJwtToken(token).Claims.ToList();
        Assert.Contains(claims, c => c.Type == "storeId" && c.Value == storeId);

        // The refreshed token still opens the worker channel.
        using var request = Authorized(HttpMethod.Get, "/api/v1/workers/me", token);
        using var me = await _client.SendAsync(request);
        var meBody = await ReadJsonAsync(me, HttpStatusCode.OK);
        Assert.Equal(storeId, meBody.Str("storeId"));
        Assert.Equal(workerDni, meBody.Str("dni"));
    }

    [Theory]
    [InlineData("not-a-real-refresh-token")]
    [InlineData("dGhpcy1pcy1ub3QtaXNzdWVkLWJ5LXRoZS1zZXJ2ZXItYXQtYWxsLXJlYWxseQ")]
    public async Task Unknown_refresh_token_returns_401(string refreshToken)
    {
        var response = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken });
        await ReadJsonAsync(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Reused_refresh_token_returns_401_and_revokes_the_rotated_one()
    {
        var manager = await SignUpManagerAsync(_client);
        var rotated = (await ReadJsonAsync(
            await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = manager.RefreshToken }), HttpStatusCode.OK))
            .Str("refreshToken");

        await ReadJsonAsync(
            await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = manager.RefreshToken }), HttpStatusCode.Unauthorized);
        // Reuse detection revoked every session of the user, including the token issued by the first refresh.
        await ReadJsonAsync(
            await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = rotated }), HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"refreshToken\":\"\"}")]
    [InlineData("{\"refreshToken\":null}")]
    public async Task Missing_or_empty_refresh_token_returns_400(string json)
    {
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        var response = await _client.PostAsync("/api/v1/auth/refresh", content);
        var body = await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("VALIDATION_FAILED", body.Str("errorCode"));
    }
}
