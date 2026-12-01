using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Infrastructure.Storage;
using Hampcoders.Electrolink.API.Shared.Infrastructure.ExternalProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Electrolink.Backend.UnitTests.AlertManagement.Infrastructure;

public class CloudinaryReportPhotoStorageTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 20, 7, 0, DateTimeKind.Utc);
    private const string PublicId = "electrolink/stores/store-1/reports/rep-1/ph-abc";

    private static CloudinaryReportPhotoStorage Storage(string cloud = "demo-cloud", string key = "123456", string secret = "s3cr3t") =>
        new(Options.Create(new CloudinarySettings { CloudName = cloud, ApiKey = key, ApiSecret = secret }),
            Options.Create(new ReportPhotoSettings()), NullLogger<CloudinaryReportPhotoStorage>.Instance);

    [Fact]
    public async Task Without_credentials_it_is_disabled_and_never_throws_on_reads()
    {
        var storage = Storage("", "", "");
        Assert.False(storage.IsEnabled);
        Assert.Null(storage.Links(PublicId, "jpg", Now));
        Assert.Null(await storage.Find(PublicId, CancellationToken.None));
        Assert.Throws<InvalidOperationException>(() => storage.SignUpload(PublicId, Now));
    }

    [Fact]
    public void Upload_signature_binds_the_public_id_private_type_formats_and_metadata_stripping()
    {
        var ticket = Storage().SignUpload(PublicId, Now);

        Assert.Equal("https://api.cloudinary.com/v1_1/demo-cloud/image/upload", ticket.Url);
        Assert.Equal(PublicId, ticket.Fields["public_id"]);
        Assert.Equal("authenticated", ticket.Fields["type"]);
        Assert.Equal("false", ticket.Fields["overwrite"]);
        Assert.Equal("jpg,jpeg,png,webp", ticket.Fields["allowed_formats"]);
        Assert.Contains("fl_force_strip", ticket.Fields["transformation"]);
        Assert.Equal("123456", ticket.Fields["api_key"]);
        Assert.Equal(ticket.Signature, ticket.Fields["signature"]);
        Assert.False(ticket.Fields.ContainsKey("api_secret"));
        Assert.DoesNotContain(ticket.Fields.Values, v => v.Contains("s3cr3t"));
        Assert.Equal(Now.AddHours(1), ticket.ExpiresAtUtc);
        // Deterministic for the same inputs, different for another public id.
        Assert.Equal(ticket.Signature, Storage().SignUpload(PublicId, Now).Signature);
        Assert.NotEqual(ticket.Signature, Storage().SignUpload(PublicId + "x", Now).Signature);
    }

    [Fact]
    public void Links_expire_after_the_lifetime_and_are_stable_within_a_bucket()
    {
        var storage = Storage();
        var links = storage.Links(PublicId, "jpg", Now)!;

        Assert.Contains("expires_at=", links.Url);
        Assert.Contains("/image/download", links.Url);
        Assert.Contains("/image/authenticated/s--", links.ThumbnailUrl);
        // Bucket 20:00–20:15, so links last until 20:15 + 60 minutes.
        Assert.Equal(new DateTime(2026, 11, 30, 21, 15, 0, DateTimeKind.Utc), links.UrlExpiresAtUtc);
        Assert.Equal(links.Url, storage.Links(PublicId, "jpg", Now.AddMinutes(5))!.Url);
    }
}
