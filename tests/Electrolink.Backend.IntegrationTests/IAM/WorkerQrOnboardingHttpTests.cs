using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.IAM;

/// <summary>EL-FEAT-045: the manager shows a store invite (code + QR); a new worker registers with it and is signed in at once.</summary>
[Collection(ApiCollection.Name)]
public sealed class WorkerQrOnboardingHttpTests(ElectroLinkApiFactory factory)
{
    private const string NewPin = "4826";
    private readonly HttpClient _client = factory.CreateClient();

    private static object JoinBody(string code, string? dni = null, string? email = null, string pin = NewPin, string fullName = "Luis Mendoza",
        string? roleLabel = "Cook") => new { inviteCode = code, fullName, email = email ?? $"worker-{Guid.NewGuid():N}@Example.com ", dni = dni ?? NextDni(), pin, roleLabel };

    private async Task<(Session Manager, string StoreId, JsonObject Invite)> StoreWithInviteAsync()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client);
        return (manager, storeId, await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/worker-invite", manager.Token));
    }

    [Fact]
    public async Task Manager_gets_an_active_invite_that_is_stable_until_rotated()
    {
        var (manager, storeId, invite) = await StoreWithInviteAsync();

        Assert.Equal(storeId, invite.Str("storeId"));
        Assert.True(invite["isActive"]!.GetValue<bool>());
        Assert.False(string.IsNullOrWhiteSpace(invite.Str("storeName")));
        var code = invite.Str("inviteCode")!;
        Assert.Matches(@"^EL-[A-Z2-9]{4}-[A-Z2-9]{4}$", code);
        Assert.Equal($"electrolink://join?code={code}", invite.Str("qrPayload"));
        Assert.True(invite["expiresAtUtc"]!.GetValue<DateTime>() > DateTime.UtcNow.AddDays(1));

        var again = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/worker-invite", manager.Token);
        Assert.Equal(code, again.Str("inviteCode"));
    }

    [Fact]
    public async Task Rotation_issues_a_new_code_and_the_old_one_is_gone()
    {
        var (manager, storeId, invite) = await StoreWithInviteAsync();
        var oldCode = invite.Str("inviteCode")!;

        var rotated = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/worker-invite/rotate", manager.Token, null, HttpStatusCode.OK);
        var newCode = rotated.Str("inviteCode")!;
        Assert.NotEqual(oldCode, newCode);
        Assert.Equal(newCode, (await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/worker-invite", manager.Token)).Str("inviteCode"));

        using var old = await _client.GetAsync($"/api/v1/auth/workers/invite/{oldCode}");
        var gone = await ReadJsonAsync(old, HttpStatusCode.Gone);
        Assert.Equal("INVITE_INVALID_OR_EXPIRED", gone.Str("errorCode"));
        using var join = await _client.PostAsJsonAsync("/api/v1/auth/workers/join", JoinBody(oldCode));
        await ReadJsonAsync(join, HttpStatusCode.Gone);
        using var fresh = await _client.GetAsync($"/api/v1/auth/workers/invite/{newCode}");
        await ReadJsonAsync(fresh, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Invite_endpoints_are_for_the_store_manager_only()
    {
        var (manager, workerDni, storeId) = await ManagerWithWorkerAsync(_client);
        var worker = await WorkerSignInAsync(_client, workerDni);
        var other = await SignUpManagerAsync(_client);
        var url = $"/api/v1/stores/{storeId}/worker-invite";

        await SendJsonAsync(_client, HttpMethod.Get, url, worker.Token, null, HttpStatusCode.Forbidden);
        await SendJsonAsync(_client, HttpMethod.Post, url + "/rotate", worker.Token, null, HttpStatusCode.Forbidden);
        await SendJsonAsync(_client, HttpMethod.Get, url, other.Token, null, HttpStatusCode.NotFound);
        using var anonymous = await _client.GetAsync(url);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        await GetJsonAsync(_client, url, manager.Token);
    }

    [Fact]
    public async Task Preview_is_public_case_insensitive_and_trimmed_and_unknown_codes_are_404()
    {
        var (_, storeId, invite) = await StoreWithInviteAsync();
        var code = invite.Str("inviteCode")!;

        using var response = await _client.GetAsync($"/api/v1/auth/workers/invite/%20{code.ToLowerInvariant()}%20");
        var body = await ReadJsonAsync(response, HttpStatusCode.OK);
        Assert.True(body["valid"]!.GetValue<bool>());
        Assert.Equal(storeId, body.Str("storeId"));
        Assert.Equal(invite.Str("storeName"), body.Str("storeName"));
        Assert.NotNull(body["expiresAtUtc"]);

        using var unknown = await _client.GetAsync("/api/v1/auth/workers/invite/EL-ZZZZ-ZZZZ");
        Assert.Equal("INVITE_INVALID_OR_EXPIRED", (await ReadJsonAsync(unknown, HttpStatusCode.NotFound)).Str("errorCode"));
    }

    [Fact]
    public async Task Expired_invite_is_refused_with_410_and_the_manager_gets_a_new_one()
    {
        var (manager, storeId, invite) = await StoreWithInviteAsync();
        var code = invite.Str("inviteCode")!;
        await factory.QueryDb(async db =>
            await db.Database.ExecuteSqlRawAsync("UPDATE iam.store_worker_invites SET expires_at_utc = now() - interval '1 minute' WHERE code = {0}", code));

        using var preview = await _client.GetAsync($"/api/v1/auth/workers/invite/{code}");
        await ReadJsonAsync(preview, HttpStatusCode.Gone);
        using var join = await _client.PostAsJsonAsync("/api/v1/auth/workers/join", JoinBody(code));
        await ReadJsonAsync(join, HttpStatusCode.Gone);

        var renewed = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/worker-invite", manager.Token);
        Assert.NotEqual(code, renewed.Str("inviteCode"));
        Assert.True(renewed["isActive"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Worker_joins_gets_a_session_and_can_use_the_worker_api_at_once()
    {
        var (manager, storeId, invite) = await StoreWithInviteAsync();
        var dni = NextDni();

        using var response = await _client.PostAsJsonAsync("/api/v1/auth/workers/join",
            JoinBody(invite.Str("inviteCode")!.ToLowerInvariant(), dni, "  New.Worker@Example.COM "));
        var session = await ReadJsonAsync(response, HttpStatusCode.Created);

        Assert.False(string.IsNullOrWhiteSpace(session.Str("accessToken")));
        Assert.Equal(session.Str("accessToken"), session.Str("token"));
        Assert.False(string.IsNullOrWhiteSpace(session.Str("refreshToken")));
        Assert.True(session["expiresIn"]!.GetValue<int>() > 0);
        Assert.Equal("WORKER", session["user"]!["role"]!.GetValue<string>());
        Assert.Equal("new.worker@example.com", session["user"]!["email"]!.GetValue<string>());
        var profile = session["worker"]!.AsObject();
        Assert.Equal((dni, "Luis Mendoza", storeId, "Cook"), (profile.Str("dni"), profile.Str("fullName"), profile.Str("storeId"), profile.Str("roleLabel")));

        var me = await GetJsonAsync(_client, "/api/v1/workers/me", session.Str("accessToken")!);
        Assert.Equal((dni, storeId), (me.Str("dni"), me.Str("storeId")));

        // The refresh token works, and DNI + PIN sign-in works too.
        using var refreshed = await _client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.Str("refreshToken") });
        await ReadJsonAsync(refreshed, HttpStatusCode.OK);
        using var signIn = await _client.PostAsJsonAsync("/api/v1/auth/worker/sign-in", new { dni, pin = NewPin });
        await ReadJsonAsync(signIn, HttpStatusCode.OK);

        // The manager sees the new account.
        var workers = await SendRawListAsync($"/api/v1/stores/{storeId}/workers", manager.Token);
        Assert.Contains(workers, w => w.Str("dni") == dni && w.Str("status") == "ACTIVE");
    }

    [Theory]
    [InlineData("fullName", "J", "TOO_SHORT")]
    [InlineData("fullName", "", "REQUIRED")]
    [InlineData("email", "not-an-email", "INVALID_EMAIL")]
    [InlineData("dni", "1234567", "INVALID_FORMAT")]
    [InlineData("pin", "123", "INVALID_FORMAT")]
    [InlineData("pin", "48261", "INVALID_FORMAT")]
    [InlineData("pin", "482615", "INVALID_FORMAT")]
    [InlineData("dni", "١٢٣٤٥٦٧٨", "INVALID_FORMAT")]
    [InlineData("pin", "1111", "INVALID_FORMAT")]
    public async Task Join_validates_each_field(string field, string value, string fieldCode)
    {
        var (_, _, invite) = await StoreWithInviteAsync();
        var body = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(JoinBody(invite.Str("inviteCode")!)))!.AsObject();
        body[field] = value;

        using var response = await _client.PostAsJsonAsync("/api/v1/auth/workers/join", body);
        var error = await ReadJsonAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(fieldCode, error["errors"]![field]![0]!.GetValue<string>());
    }

    [Fact]
    public async Task Duplicate_dni_or_email_is_409_and_keeps_the_existing_account()
    {
        var (_, workerDni, _) = await ManagerWithWorkerAsync(_client);
        var (_, _, invite) = await StoreWithInviteAsync();
        var code = invite.Str("inviteCode")!;
        var email = $"dup-{Guid.NewGuid():N}@example.com";
        var dni = NextDni();
        using var first = await _client.PostAsJsonAsync("/api/v1/auth/workers/join", JoinBody(code, dni, email));
        await ReadJsonAsync(first, HttpStatusCode.Created);

        using var sameDni = await _client.PostAsJsonAsync("/api/v1/auth/workers/join", JoinBody(code, dni));
        Assert.Equal("WORKER_ALREADY_EXISTS", (await ReadJsonAsync(sameDni, HttpStatusCode.Conflict)).Str("errorCode"));
        using var sameEmail = await _client.PostAsJsonAsync("/api/v1/auth/workers/join", JoinBody(code, email: email.ToUpperInvariant()));
        Assert.Equal("EMAIL_ALREADY_REGISTERED", (await ReadJsonAsync(sameEmail, HttpStatusCode.Conflict)).Str("errorCode"));
        // A DNI provisioned by another store's manager is taken as well.
        using var otherStore = await _client.PostAsJsonAsync("/api/v1/auth/workers/join", JoinBody(code, workerDni));
        Assert.Equal("WORKER_ALREADY_EXISTS", (await ReadJsonAsync(otherStore, HttpStatusCode.Conflict)).Str("errorCode"));
    }

    [Fact]
    public async Task Manager_provisioning_stops_at_the_same_plan_worker_limit()
    {
        var (manager, _, storeId) = await ManagerWithWorkerAsync(_client); // one worker already; BASIC allows 10
        for (var i = 0; i < 9; i++)
            await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/workers", manager.Token,
                new { dni = NextDni(), fullName = "Extra Worker", pin = WorkerPin }, HttpStatusCode.Created);
        var over = await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/workers", manager.Token,
            new { dni = NextDni(), fullName = "One Too Many", pin = WorkerPin }, HttpStatusCode.Conflict);
        Assert.Equal("PLAN_LIMIT_REACHED", over.Str("errorCode"));
        // Join through the QR invite is refused as well.
        var invite = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/worker-invite", manager.Token);
        using var join = await _client.PostAsJsonAsync("/api/v1/auth/workers/join", JoinBody(invite.Str("inviteCode")!));
        await ReadJsonAsync(join, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Join_stops_at_the_plan_worker_limit()
    {
        var (_, _, invite) = await StoreWithInviteAsync(); // BASIC plan: 10 workers, one already provisioned
        var code = invite.Str("inviteCode")!;
        for (var i = 0; i < 9; i++)
        {
            using var ok = await _client.PostAsJsonAsync("/api/v1/auth/workers/join", JoinBody(code));
            await ReadJsonAsync(ok, HttpStatusCode.Created);
        }
        using var over = await _client.PostAsJsonAsync("/api/v1/auth/workers/join", JoinBody(code));
        Assert.Equal("PLAN_LIMIT_REACHED", (await ReadJsonAsync(over, HttpStatusCode.Conflict)).Str("errorCode"));
    }

    [Fact]
    public async Task Join_and_rotation_are_recorded_in_the_store_audit_log()
    {
        var (manager, storeId, invite) = await StoreWithInviteAsync();
        using var join = await _client.PostAsJsonAsync("/api/v1/auth/workers/join", JoinBody(invite.Str("inviteCode")!));
        var session = await ReadJsonAsync(join, HttpStatusCode.Created);
        await SendJsonAsync(_client, HttpMethod.Post, $"/api/v1/stores/{storeId}/worker-invite/rotate", manager.Token, null, HttpStatusCode.OK);

        var joined = await SingleEventAsync(manager.Token, storeId, "WORKER_JOINED_VIA_QR");
        Assert.Equal(("OPERATIONS", "Mobile", "Worker", session.Str("userId"), "Luis Mendoza"),
            (joined.Str("category"), joined.Str("clientChannel"), joined.Str("targetType"), joined.Str("targetId"), joined.Str("targetName")));
        Assert.Contains("joined", joined.Str("summary"));

        var rotated = await SingleEventAsync(manager.Token, storeId, "WORKER_INVITE_ROTATED");
        Assert.Equal(("SECURITY", "Web", "Manager"), (rotated.Str("category"), rotated.Str("clientChannel"), rotated.Str("actorRole")));
    }

    private async Task<List<JsonObject>> SendRawListAsync(string url, string token)
    {
        using var request = Authorized(HttpMethod.Get, url, token);
        using var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsArray().Select(n => n!.AsObject()).ToList();
    }

    /// <summary>Audit entries are written in the background: poll for up to 10 s.</summary>
    private async Task<JsonObject> SingleEventAsync(string token, string storeId, string eventType)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var page = await GetJsonAsync(_client, $"/api/v1/stores/{storeId}/audit-logs?eventType={eventType}", token);
            var items = page["items"]!.AsArray();
            if (items.Count > 0) return Assert.Single(items)!.AsObject();
            Assert.True(DateTime.UtcNow < deadline, $"{eventType} never reached the audit log");
            await Task.Delay(200);
        }
    }
}
