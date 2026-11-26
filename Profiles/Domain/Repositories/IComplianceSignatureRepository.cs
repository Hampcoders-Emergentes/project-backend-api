using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;

namespace Hampcoders.Electrolink.API.Profiles.Domain.Repositories;

/// <summary>Compliance signatures of the store managers (latest one per store is in use).</summary>
public interface IComplianceSignatureRepository
{
    void Add(ComplianceSignature signature);
    Task<ComplianceSignature?> LatestSignature(string storeId, CancellationToken ct);
    Task Save(CancellationToken ct);
}
