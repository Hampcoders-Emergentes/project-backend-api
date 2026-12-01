using System.Collections.Concurrent;
using Hampcoders.Electrolink.API.AlertManagement.Application;

namespace Electrolink.Backend.IntegrationTests.Infrastructure;

/// <summary>
///     In-memory stand-in for the photo storage provider. Tests "upload" a file with <see cref="Upload"/> (what the phone does
///     against the provider) and can make the provider fail.
/// </summary>
public sealed class FakeReportPhotoStorage : IReportPhotoStorage
{
    private readonly ConcurrentDictionary<string, StoredReportPhoto> _files = new(StringComparer.Ordinal);
    private readonly ConcurrentBag<string> _deleted = [];

    public bool IsEnabled => true;
    public volatile bool Failing;

    public IReadOnlyCollection<string> Deleted => _deleted;

    public void Upload(string providerId, string format = "jpg", long sizeBytes = 120_000) =>
        _files[providerId] = new StoredReportPhoto(providerId, format, sizeBytes, 1280, 960);

    public bool Exists(string providerId) => _files.ContainsKey(providerId);

    public ReportPhotoUploadTicket SignUpload(string providerId, DateTime nowUtc)
    {
        var timestamp = new DateTimeOffset(nowUtc).ToUnixTimeSeconds();
        var fields = new Dictionary<string, string>
        {
            ["public_id"] = providerId, ["type"] = "authenticated", ["timestamp"] = timestamp.ToString(),
            ["api_key"] = "test-key", ["signature"] = "test-signature"
        };
        return new("https://storage.test/upload", fields, "test-signature", timestamp, "test-key", nowUtc.AddHours(1));
    }

    public Task<StoredReportPhoto?> Find(string providerId, CancellationToken ct)
    {
        if (Failing) throw new ReportPhotoStorageException("Provider down.");
        return Task.FromResult(_files.TryGetValue(providerId, out var file) ? file : null);
    }

    public ReportPhotoLinks? Links(string providerId, string format, DateTime nowUtc) =>
        new($"https://storage.test/download/{providerId}.{format}?expires=1", nowUtc.AddHours(1), $"https://storage.test/thumb/{providerId}.{format}");

    public Task<bool> Delete(string providerId, CancellationToken ct)
    {
        if (Failing) throw new ReportPhotoStorageException("Provider down.");
        _files.TryRemove(providerId, out _);
        _deleted.Add(providerId);
        return Task.FromResult(true);
    }
}
