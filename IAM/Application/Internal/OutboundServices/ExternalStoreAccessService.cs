using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;

/// <summary>Store ownership checks and store facts through the StoreManagement ACL.</summary>
public sealed class ExternalStoreAccessService(IStoreAccessFacade stores)
{
    public Task<bool> CanManage(UserId actor, string storeId, CancellationToken ct) => stores.CanManage(actor, storeId, ct);

    /// <summary>Name of the store, or null when it does not exist (no authorization: used by the public invite flow).</summary>
    public Task<string?> StoreName(string storeId, CancellationToken ct) => stores.StoreName(storeId, ct);

    /// <summary>Owner of the store, or null when it does not exist.</summary>
    public Task<UserId?> OwnerOf(string storeId, CancellationToken ct) => stores.OwnerOf(storeId, ct);
}
