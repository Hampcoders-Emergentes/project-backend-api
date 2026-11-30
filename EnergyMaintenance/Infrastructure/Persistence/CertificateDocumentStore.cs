using Hampcoders.Electrolink.API.EnergyMaintenance.Application;
using Hampcoders.Electrolink.API.Shared.Infrastructure;

namespace Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.Persistence;

/// <summary>Certificate files in the platform file storage, one folder per equipment.</summary>
public sealed class CertificateDocumentStore(IFileStorageProvider storage) : ICertificateDocumentStore
{
    public static string Folder(string storeId, string equipmentId) => $"electrolink/stores/{storeId}/certificates/{equipmentId}";

    public async Task<StoredCertificateDocument> Save(string storeId, string equipmentId, Stream content, string format, CancellationToken ct)
    {
        var folder = Folder(storeId, equipmentId);
        var result = await storage.UploadAsync(content, $"certificate-{Guid.NewGuid():N}.{format}", folder);
        return new(result.PublicUrl, result.ProviderId, folder);
    }

    public Task Discard(StoredCertificateDocument document) => storage.DeleteAsync(document.ProviderId, document.Folder);
}
