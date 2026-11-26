using Hampcoders.Electrolink.API.Profiles.Domain.Repositories;
using Hampcoders.Electrolink.API.Profiles.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.Profiles.Application.ACL;

public sealed class ComplianceSignatureFacade(IComplianceSignatureRepository signatures) : IComplianceSignatureFacade
{
    public async Task<ComplianceSignatureSnapshot?> LatestSignature(string storeId, CancellationToken ct) =>
        await signatures.LatestSignature(storeId, ct) is { } s ? new(s.Id, s.SignerName, s.SignerTitle, s.SignedAtUtc, s.ImagePng) : null;
}
