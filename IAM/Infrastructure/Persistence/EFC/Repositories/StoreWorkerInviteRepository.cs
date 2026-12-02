using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.IAM.Infrastructure.Persistence.EFC.Repositories;

public sealed class StoreWorkerInviteRepository(ElectroLinkDbContext context) : IStoreWorkerInviteRepository
{
    public async Task AddAsync(StoreWorkerInvite invite) => await context.Set<StoreWorkerInvite>().AddAsync(invite);

    public Task<StoreWorkerInvite?> FindActiveAsync(string storeId, DateTime nowUtc, CancellationToken ct) =>
        context.Set<StoreWorkerInvite>().Where(i => i.StoreId == storeId && i.RevokedAtUtc == null && i.ExpiresAtUtc > nowUtc)
            .OrderByDescending(i => i.CreatedAtUtc).FirstOrDefaultAsync(ct);

    public Task<List<StoreWorkerInvite>> ListUnrevokedAsync(string storeId, CancellationToken ct) =>
        context.Set<StoreWorkerInvite>().Where(i => i.StoreId == storeId && i.RevokedAtUtc == null).ToListAsync(ct);

    public Task<StoreWorkerInvite?> FindByCodeAsync(string code, CancellationToken ct) =>
        context.Set<StoreWorkerInvite>().AsNoTracking().FirstOrDefaultAsync(i => i.Code == code, ct);
}
