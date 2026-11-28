using System.Net;
using System.Net.Http.Headers;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;

namespace Electrolink.Backend.IntegrationTests.Profiles;

/// <summary>The signed upload returns everything a direct upload needs; multipart uploads are checked before storage.</summary>
[Collection(ApiCollection.Name)]
public sealed class ProfilePhotoHttpTests(ElectroLinkApiFactory factory)
{
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Upload_url_returns_api_key_and_the_signed_parameters()
    {
        var token = await CompletedAsync();
        var signed = await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/profiles/me/photo/upload-url", token, null, HttpStatusCode.OK);

        Assert.False(string.IsNullOrEmpty(signed.Str("apiKey")));
        Assert.EndsWith("/avatar", signed.Str("folder"));
        Assert.Equal("jpg,jpeg,png,webp", signed.Str("allowedFormats"));
        Assert.Equal(5L * 1024 * 1024, signed["maxBytes"]!.GetValue<long>());
        Assert.False(string.IsNullOrEmpty(signed.Str("signature")));
    }

    [Fact]
    public async Task Valid_png_is_uploaded()
    {
        var token = await CompletedAsync();
        var profile = await Upload(token, [.. PngHeader, .. new byte[256]], "me.png", HttpStatusCode.OK);
        Assert.False(string.IsNullOrEmpty(profile.Str("profilePictureUrl")));
    }

    [Fact]
    public async Task Non_image_content_is_rejected_even_with_an_image_extension()
    {
        var token = await CompletedAsync();
        var body = await Upload(token, "not an image at all"u8.ToArray(), "me.png", HttpStatusCode.BadRequest);
        Assert.Equal("UNSUPPORTED_FORMAT", body["errors"]!["file"]![0]!.GetValue<string>());

        var gif = await Upload(token, [.. "GIF89a"u8.ToArray(), .. new byte[64]], "me.gif", HttpStatusCode.BadRequest);
        Assert.Equal("UNSUPPORTED_FORMAT", gif["errors"]!["file"]![0]!.GetValue<string>());
    }

    [Fact]
    public async Task File_over_5_MB_is_413()
    {
        var token = await CompletedAsync();
        var big = new byte[5 * 1024 * 1024 + 1];
        PngHeader.CopyTo(big, 0);
        var body = await Upload(token, big, "big.png", HttpStatusCode.RequestEntityTooLarge);
        Assert.Equal("PAYLOAD_TOO_LARGE", body.Str("errorCode"));
    }

    [Fact]
    public async Task Registering_a_photo_validates_format_and_size()
    {
        var token = await CompletedAsync();
        await SendJsonAsync(_client, HttpMethod.Put, "/api/v1/profiles/me/photo", token,
            new { providerId = "p", publicUrl = "https://res.cloudinary.com/x/p.gif", format = "gif", sizeBytes = 1000 }, HttpStatusCode.BadRequest);
        await SendJsonAsync(_client, HttpMethod.Put, "/api/v1/profiles/me/photo", token,
            new { providerId = "p", publicUrl = "https://res.cloudinary.com/x/p.png", format = "png", sizeBytes = 6 * 1024 * 1024 }, HttpStatusCode.BadRequest);
    }

    private async Task<string> CompletedAsync()
    {
        var manager = await SignUpManagerAsync(_client);
        return await CompleteProfileAsync(_client, manager.Token, CompleteProfileBody(NextDni()));
    }

    private async Task<System.Text.Json.Nodes.JsonObject> Upload(string token, byte[] bytes, string fileName, HttpStatusCode expected)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", fileName);
        using var request = Authorized(HttpMethod.Post, "/api/v1/profiles/me/picture", token);
        request.Content = form;
        using var response = await _client.SendAsync(request);
        return await ReadJsonAsync(response, expected);
    }
}
