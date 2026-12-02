using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;

namespace Hampcoders.Electrolink.API.IAM.Domain.Repositories;

public interface IStoreWorkerInviteRepository
{
    Task AddAsync(StoreWorkerInvite invite);

    /// <summary>The store's newest invite that is neither revoked nor expired.</summary>
    Task<StoreWorkerInvite?> FindActiveAsync(string storeId, DateTime nowUtc, CancellationToken ct);

    /// <summary>Every invite of the store that is not revoked yet (expired ones included), tracked for revocation.</summary>
    Task<List<StoreWorkerInvite>> ListUnrevokedAsync(string storeId, CancellationToken ct);

    /// <summary>The invite with this normalized code, whatever its state.</summary>
    Task<StoreWorkerInvite?> FindByCodeAsync(string code, CancellationToken ct);
}
