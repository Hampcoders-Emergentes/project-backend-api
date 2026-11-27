using System.Net;
using System.Net.Http.Json;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Microsoft.EntityFrameworkCore;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.IAM;

/// <summary>Emails match regardless of casing and surrounding spaces; passwords need 8 to 128 characters everywhere.</summary>
[Collection(ApiCollection.Name)]
public sealed class EmailAndPasswordPolicyHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Sign_in_and_forgot_password_ignore_email_casing_and_spaces()
    {
        var local = $"Mixed.Case-{Guid.NewGuid():N}";
        var typed = $"{local}@Example.COM";
        var stored = typed.ToLowerInvariant();

        var signUp = await ReadJsonAsync(await _client.PostAsJsonAsync("/api/v1/auth/sign-up",
            new { email = $"  {typed} ", password = Password, passwordConfirmation = Password, role = "Manager" }), HttpStatusCode.Created);
        Assert.Equal(stored, signUp.Str("email"));

        foreach (var variant in new[] { stored, stored.ToUpperInvariant(), $"  {typed}\t" })
        {
            var signIn = await ReadJsonAsync(await _client.PostAsJsonAsync("/api/v1/auth/sign-in", new { email = variant, password = Password }),
                HttpStatusCode.OK);
            Assert.Equal(signUp.Str("userId"), signIn.Str("userId"));
        }

        await ReadJsonAsync(await _client.PostAsJsonAsync("/api/v1/auth/forgot-password", new { email = stored.ToUpperInvariant() }),
            HttpStatusCode.OK);
        var resetRequested = await factory.QueryDb(db => db.Set<User>().AsNoTracking()
            .Where(u => u.Email.Value == stored).Select(u => u.PasswordResetToken != null).SingleAsync());
        Assert.True(resetRequested);
    }

    [Fact]
    public async Task Sign_up_with_an_existing_email_in_other_casing_is_EMAIL_ALREADY_REGISTERED()
    {
        var email = $"dup-{Guid.NewGuid():N}@example.com";
        await ReadJsonAsync(await _client.PostAsJsonAsync("/api/v1/auth/sign-up",
            new { email, password = Password, passwordConfirmation = Password, role = "Manager" }), HttpStatusCode.Created);

        var duplicate = await ReadJsonAsync(await _client.PostAsJsonAsync("/api/v1/auth/sign-up",
            new { email = " " + email.ToUpperInvariant(), password = Password, passwordConfirmation = Password, role = "Manager" }),
            HttpStatusCode.BadRequest);
        Assert.Equal("EMAIL_ALREADY_REGISTERED", duplicate.Str("errorCode"));
    }

    [Theory]
    [InlineData("a")]
    [InlineData("1234567")]
    public async Task Sign_up_rejects_passwords_shorter_than_8_characters(string password)
    {
        var email = $"short-{Guid.NewGuid():N}@example.com";
        var body = await ReadJsonAsync(await _client.PostAsJsonAsync("/api/v1/auth/sign-up",
            new { email, password, passwordConfirmation = password, role = "Manager" }), HttpStatusCode.BadRequest);

        Assert.Equal("PASSWORD_REJECTED", body.Str("errorCode"));
        Assert.Equal("PASSWORD_LENGTH", body["errors"]!["password"]![0]!.GetValue<string>());
        // Nothing was created: the same email can still register with a valid password.
        await ReadJsonAsync(await _client.PostAsJsonAsync("/api/v1/auth/sign-up",
            new { email, password = Password, passwordConfirmation = Password, role = "Manager" }), HttpStatusCode.Created);
    }

    [Fact]
    public async Task Change_password_enforces_the_same_length_rule()
    {
        var manager = await SignUpManagerAsync(_client);
        var route = $"/api/v1/users/{manager.UserId}/password";

        var rejected = await SendJsonAsync(_client, HttpMethod.Put, route, manager.Token,
            new { currentPassword = Password, newPassword = "short" }, HttpStatusCode.BadRequest);
        Assert.Equal("PASSWORD_REJECTED", rejected.Str("errorCode"));
        Assert.Equal("PASSWORD_LENGTH", rejected["errors"]!["newPassword"]![0]!.GetValue<string>());

        // The old password still works, then a valid change succeeds and the new one signs in.
        const string newPassword = "Another-Valid-Pass-2";
        await SendJsonAsync(_client, HttpMethod.Put, route, manager.Token,
            new { currentPassword = Password, newPassword }, HttpStatusCode.OK);
        var email = await factory.QueryDb(db => db.Set<User>().AsNoTracking()
            .Where(u => u.Id == Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects.UserId.From(manager.UserId))
            .Select(u => u.Email.Value).SingleAsync());
        await ReadJsonAsync(await _client.PostAsJsonAsync("/api/v1/auth/sign-in", new { email, password = newPassword }), HttpStatusCode.OK);
    }
}
