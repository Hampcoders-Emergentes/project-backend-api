using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.Profiles.Infrastructure.Persistence.EFC.Repositories;

public sealed class ComplianceSignatureRepository(ElectroLinkDbContext context) : IComplianceSignatureRepository
{
    public void Add(ComplianceSignature signature) => context.Set<ComplianceSignature>().Add(signature);

    public Task<ComplianceSignature?> LatestSignature(string storeId, CancellationToken ct) =>
        context.Set<ComplianceSignature>().AsNoTracking().Where(s => s.StoreId == storeId)
            .OrderByDescending(s => s.SignedAtUtc).ThenBy(s => s.Id).FirstOrDefaultAsync(ct);

    public Task Save(CancellationToken ct) => context.SaveChangesAsync(ct);
}
