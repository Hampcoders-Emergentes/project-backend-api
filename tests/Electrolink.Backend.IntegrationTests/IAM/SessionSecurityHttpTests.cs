using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.IAM;

/// <summary>US37 S3 manager lockout, uniform sign-in errors and TS05 logout / session revocation.</summary>
[Collection(ApiCollection.Name)]
public sealed class SessionSecurityHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Five_wrong_passwords_lock_the_manager_for_15_minutes_even_with_the_right_password()
    {
        var (email, _) = await SignUpAsync();

        for (var attempt = 1; attempt <= 4; attempt++)
            AssertUniform401(await ReadJsonAsync(await SignIn(email, "Wrong-password-123"), HttpStatusCode.Unauthorized));

        var before = DateTime.UtcNow;
        using var fifth = await SignIn(email, "Wrong-password-123");
        var locked = await ReadJsonAsync(fifth, HttpStatusCode.Locked);
        Assert.Equal("ACCOUNT_LOCKED", locked.Str("errorCode"));
        var lockedUntil = locked["lockedUntilUtc"]!.GetValue<DateTime>().ToUniversalTime();
        Assert.InRange(lockedUntil, before.AddMinutes(14), DateTime.UtcNow.AddMinutes(16));
        var retryAfter = int.Parse(fifth.Headers.RetryAfter!.ToString());
        Assert.InRange(retryAfter, 800, 900);

        // Locked: the right password is refused too.
        using var right = await SignIn(email, Password);
        Assert.Equal("ACCOUNT_LOCKED", (await ReadJsonAsync(right, HttpStatusCode.Locked)).Str("errorCode"));
    }

    [Fact]
    public async Task A_successful_sign_in_resets_the_failure_counter()
    {
        var (email, _) = await SignUpAsync();
        for (var attempt = 1; attempt <= 4; attempt++)
            await ReadJsonAsync(await SignIn(email, "Wrong-password-123"), HttpStatusCode.Unauthorized);
        await ReadJsonAsync(await SignIn(email, Password), HttpStatusCode.OK);

        // Four more failures stay below the threshold because the counter restarted.
        for (var attempt = 1; attempt <= 4; attempt++)
            await ReadJsonAsync(await SignIn(email, "Wrong-password-123"), HttpStatusCode.Unauthorized);
        await ReadJsonAsync(await SignIn(email, Password), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Unknown_email_and_wrong_password_get_the_same_401_without_internal_messages()
    {
        var (email, _) = await SignUpAsync();
        var wrong = await ReadJsonAsync(await SignIn(email, "Wrong-password-123"), HttpStatusCode.Unauthorized);
        var unknown = await ReadJsonAsync(await SignIn($"nobody-{Guid.NewGuid():N}@example.com", Password), HttpStatusCode.Unauthorized);
        AssertUniform401(wrong);
        AssertUniform401(unknown);
        Assert.Equal(wrong.Str("detail"), unknown.Str("detail"));
    }

    [Fact]
    public async Task Logout_with_a_refresh_token_revokes_only_that_session()
    {
        var (email, signUp) = await SignUpAsync();
        var second = await ReadJsonAsync(await SignIn(email, Password), HttpStatusCode.OK);

        using var logout = await _client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = signUp.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        await ReadJsonAsync(await Refresh(signUp.RefreshToken), HttpStatusCode.Unauthorized);
        await ReadJsonAsync(await Refresh(second.Str("refreshToken")!), HttpStatusCode.OK);

        // Idempotent: logging out the same token again is still 204.
        using var again = await _client.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = signUp.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
    }

    [Fact]
    public async Task Logout_with_only_the_access_token_revokes_every_session()
    {
        var (email, signUp) = await SignUpAsync();
        var second = await ReadJsonAsync(await SignIn(email, Password), HttpStatusCode.OK);

        using var request = Authorized(HttpMethod.Post, "/api/v1/auth/logout", signUp.Token);
        using var logout = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        await ReadJsonAsync(await Refresh(signUp.RefreshToken), HttpStatusCode.Unauthorized);
        await ReadJsonAsync(await Refresh(second.Str("refreshToken")!), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_without_any_credential_is_401()
    {
        using var logout = await _client.PostAsJsonAsync("/api/v1/auth/logout", new { });
        Assert.Equal("UNAUTHENTICATED", (await ReadJsonAsync(logout, HttpStatusCode.Unauthorized)).Str("errorCode"));
    }

    [Fact]
    public async Task Worker_can_log_out_and_its_refresh_token_stops_working()
    {
        var (_, workerDni, _) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, workerDni);

        using var request = Authorized(HttpMethod.Post, "/api/v1/auth/logout", worker.Token);
        using var logout = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        await ReadJsonAsync(await Refresh(worker.RefreshToken), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Changing_the_password_revokes_every_refresh_token()
    {
        var (email, signUp) = await SignUpAsync();
        var second = await ReadJsonAsync(await SignIn(email, Password), HttpStatusCode.OK);

        await SendJsonAsync(_client, HttpMethod.Put, $"/api/v1/users/{signUp.UserId}/password", signUp.Token,
            new { currentPassword = Password, newPassword = "Another-Strong-Pass-2" }, HttpStatusCode.OK);

        await ReadJsonAsync(await Refresh(signUp.RefreshToken), HttpStatusCode.Unauthorized);
        await ReadJsonAsync(await Refresh(second.Str("refreshToken")!), HttpStatusCode.Unauthorized);
        // The new password works and starts a fresh session.
        var fresh = await ReadJsonAsync(await SignIn(email, "Another-Strong-Pass-2"), HttpStatusCode.OK);
        await ReadJsonAsync(await Refresh(fresh.Str("refreshToken")!), HttpStatusCode.OK);
    }

    private static void AssertUniform401(JsonObject body)
    {
        Assert.Equal("UNAUTHENTICATED", body.Str("errorCode"));
        Assert.Null(body["error"]);
        Assert.DoesNotContain("username", body.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    private async Task<(string Email, Session Session)> SignUpAsync()
    {
        var email = $"manager-{Guid.NewGuid():N}@example.com";
        var body = await ReadJsonAsync(await _client.PostAsJsonAsync("/api/v1/auth/sign-up",
            new { email, password = Password, passwordConfirmation = Password, role = "Manager" }), HttpStatusCode.Created);
        return (email, new(body.Str("userId")!, body.Str("token")!, body.Str("refreshToken")!));
    }

    private Task<HttpResponseMessage> SignIn(string email, string password) =>
        _client.PostAsJsonAsync("/api/v1/auth/sign-in", new { email, password });

    private Task<HttpResponseMessage> Refresh(string refreshToken) =>
        _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken });
}
