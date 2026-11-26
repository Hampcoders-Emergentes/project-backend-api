using Hampcoders.Electrolink.API.Profiles.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.Profiles.Application.Internal.CommandServices;

public sealed record RegisterSignatureCommand(UserId Actor, string StoreId, string SignerName, string SignerTitle, string ImageBase64);
public sealed record GetSignatureQuery(UserId Actor, string StoreId);

public sealed record ComplianceSignatureResource(string Id, string StoreId, string SignerName, string SignerTitle, string Sha256, int WidthPx,
    int HeightPx, DateTime SignedAtUtc);

/// <summary>The store manager's digital compliance signature (US40), embedded in official OHS documents.</summary>
public sealed class ComplianceSignatureService(IStoreAccessFacade stores, IComplianceSignatureRepository repository, ISignatureImageReader images)
{
    /// <summary>Stores a new signature (base64 PNG, optionally as a data URL); it becomes the one used in documents.</summary>
    public async Task<ComplianceSignatureResource> Handle(RegisterSignatureCommand command, CancellationToken ct)
    {
        await stores.RequireStore(command.Actor, command.StoreId, ct);
        var png = DecodeBase64Png(command.ImageBase64);
        var (width, height) = images.Inspect(png);
        var signature = ComplianceSignature.Register(command.StoreId, command.SignerName, command.SignerTitle, png, width, height,
            command.Actor.Value, DateTime.UtcNow);
        repository.Add(signature);
        await repository.Save(ct);
        return Resource(signature);
    }

    public async Task<ComplianceSignatureResource> Handle(GetSignatureQuery query, CancellationToken ct)
    {
        await stores.RequireStore(query.Actor, query.StoreId, ct);
        return Resource(await repository.LatestSignature(query.StoreId, ct) ?? throw new HierarchyNotFoundException());
    }

    public async Task<(byte[] Png, string Sha256)> SignatureImage(GetSignatureQuery query, CancellationToken ct)
    {
        await stores.RequireStore(query.Actor, query.StoreId, ct);
        var signature = await repository.LatestSignature(query.StoreId, ct) ?? throw new HierarchyNotFoundException();
        return (signature.ImagePng, signature.Sha256);
    }

    private static byte[] DecodeBase64Png(string value)
    {
        var text = (value ?? "").Trim();
        const string prefix = "data:image/png;base64,";
        if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) text = text[prefix.Length..];
        if (text.Length == 0 || text.Length > (ComplianceSignature.MaxImageBytes + 2) / 3 * 4 + 4)
            throw new ArgumentException($"imageBase64 must contain a PNG of at most {ComplianceSignature.MaxImageBytes / 1024} KB.");
        var buffer = new byte[text.Length * 3 / 4 + 3];
        if (!Convert.TryFromBase64String(text, buffer, out var written)) throw new ArgumentException("imageBase64 is not valid base64.");
        return buffer[..written];
    }

    private static ComplianceSignatureResource Resource(ComplianceSignature s) =>
        new(s.Id, s.StoreId, s.SignerName, s.SignerTitle, s.Sha256, s.WidthPx, s.HeightPx, s.SignedAtUtc);
}
