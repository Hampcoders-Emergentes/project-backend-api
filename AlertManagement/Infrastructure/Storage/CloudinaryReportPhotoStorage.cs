using System.Globalization;
using System.Net;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Hampcoders.Electrolink.API.AlertManagement.Application;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Shared.Infrastructure.ExternalProviders;
using Microsoft.Extensions.Options;

namespace Hampcoders.Electrolink.API.AlertManagement.Infrastructure.Storage;

/// <summary>
///     Report photos on Cloudinary as <c>authenticated</c> assets: nothing is reachable through a public URL. The full image is
///     delivered through the provider's private download endpoint with an expiry; the thumbnail through a signed delivery URL.
///     The API secret never leaves the server: clients only receive a signature for one upload.
/// </summary>
public sealed class CloudinaryReportPhotoStorage : IReportPhotoStorage
{
    private const string DeliveryType = "authenticated";
    /// <summary>Cloudinary refuses an upload signature older than this.</summary>
    private static readonly TimeSpan SignatureLifetime = TimeSpan.FromHours(1);
    /// <summary>Links are renewed per bucket so repeated reads within it return the same URLs (client caches keep working).</summary>
    private static readonly TimeSpan LinkBucket = TimeSpan.FromMinutes(15);

    // Created only when credentials exist: the SDK refuses an empty account, and alert reads must keep working without photos.
    private readonly Cloudinary? _client;
    private Cloudinary Client => _client ?? throw new InvalidOperationException("Photo storage is not configured.");
    private readonly CloudinarySettings _account;
    private readonly ReportPhotoSettings _settings;
    private readonly ILogger<CloudinaryReportPhotoStorage> _logger;

    public CloudinaryReportPhotoStorage(IOptions<CloudinarySettings> account, IOptions<ReportPhotoSettings> settings,
        ILogger<CloudinaryReportPhotoStorage> logger)
    {
        _account = account.Value;
        _settings = settings.Value;
        _logger = logger;
        if (IsEnabled) _client = new Cloudinary(new Account(_account.CloudName, _account.ApiKey, _account.ApiSecret));
    }

    public bool IsEnabled => !string.IsNullOrWhiteSpace(_account.CloudName) && !string.IsNullOrWhiteSpace(_account.ApiKey)
                             && !string.IsNullOrWhiteSpace(_account.ApiSecret);

    public ReportPhotoUploadTicket SignUpload(string providerId, DateTime nowUtc)
    {
        if (!IsEnabled) throw new InvalidOperationException("Photo storage is not configured.");
        var timestamp = new DateTimeOffset(nowUtc).ToUnixTimeSeconds();
        // Every signed value must be sent back unchanged: the signature binds the upload to this public id (so it cannot land
        // in another report's folder or replace an existing file), to the allowed formats and to the metadata-stripping
        // incoming transformation.
        var signed = new SortedDictionary<string, object>(StringComparer.Ordinal)
        {
            ["allowed_formats"] = string.Join(",", ReportPhotoRules.AllowedFormats),
            ["overwrite"] = "false",
            ["public_id"] = providerId,
            ["timestamp"] = timestamp.ToString(CultureInfo.InvariantCulture),
            ["type"] = DeliveryType
        };
        if (!string.IsNullOrWhiteSpace(_settings.IncomingTransformation)) signed["transformation"] = _settings.IncomingTransformation;
        var signature = Client.Api.SignParameters(signed);
        var fields = signed.ToDictionary(kv => kv.Key, kv => (string)kv.Value, StringComparer.Ordinal);
        fields["api_key"] = _account.ApiKey;
        fields["signature"] = signature;
        return new($"https://api.cloudinary.com/v1_1/{_account.CloudName}/image/upload", fields, signature, timestamp, _account.ApiKey,
            nowUtc + SignatureLifetime);
    }

    public async Task<StoredReportPhoto?> Find(string providerId, CancellationToken ct)
    {
        if (!IsEnabled) return null;
        GetResourceResult result;
        try
        {
            result = await Client.GetResourceAsync(new GetResourceParams(providerId) { Type = DeliveryType, ResourceType = ResourceType.Image }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new ReportPhotoStorageException("The photo storage provider could not be reached.", ex);
        }
        if (result.StatusCode == HttpStatusCode.NotFound) return null;
        if (result.Error != null || result.StatusCode != HttpStatusCode.OK)
            throw new ReportPhotoStorageException($"The photo storage provider failed ({(int)result.StatusCode}).");
        // Only an authenticated asset with exactly the issued id counts: never trust a public copy with a similar name.
        if (!string.Equals(result.PublicId, providerId, StringComparison.Ordinal) || !string.Equals(result.Type, DeliveryType, StringComparison.Ordinal))
            return null;
        return new(result.PublicId, (result.Format ?? "").ToLowerInvariant(), result.Bytes, result.Width, result.Height);
    }

    public ReportPhotoLinks? Links(string providerId, string format, DateTime nowUtc)
    {
        if (!IsEnabled) return null;
        try
        {
            var bucketStart = new DateTime(nowUtc.Ticks - nowUtc.Ticks % LinkBucket.Ticks, DateTimeKind.Utc);
            var expiresAt = bucketStart + LinkBucket + TimeSpan.FromMinutes(Math.Clamp(_settings.UrlLifetimeMinutes, 5, 24 * 60));
            var url = Client.DownloadPrivate(providerId, false, format, DeliveryType, new DateTimeOffset(expiresAt).ToUnixTimeSeconds(),
                ResourceType.Image.ToString().ToLowerInvariant());
            var thumbnail = Client.Api.UrlImgUp.Secure(true).Signed(true).Type(DeliveryType)
                .Transform(new Transformation().Width(400).Height(300).Crop("fill").Quality("auto"))
                .BuildUrl(providerId + "." + format);
            return new(url, expiresAt, thumbnail);
        }
        catch (Exception ex)
        {
            // A read never fails because of a link: the photo is still listed, without URLs.
            _logger.LogError(ex, "[ReportPhotos] Could not sign links for {ProviderId}", providerId);
            return null;
        }
    }

    public async Task<bool> Delete(string providerId, CancellationToken ct)
    {
        if (!IsEnabled) return false;
        DeletionResult result;
        try
        {
            result = await Client.DestroyAsync(new DeletionParams(providerId)
            {
                Type = DeliveryType, ResourceType = ResourceType.Image, Invalidate = true
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new ReportPhotoStorageException("The photo storage provider could not be reached.", ex);
        }
        if (result.Error != null) throw new ReportPhotoStorageException("The photo storage provider failed: " + result.Error.Message);
        return result.Result is "ok" or "not found";
    }
}
