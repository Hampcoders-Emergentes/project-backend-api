using Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.IAM.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Subscriptions.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.IAM.Application.Internal.CommandServices;

/// <summary>The store owner's plan caps the worker accounts of a store, however they are created (manager or QR invite).</summary>
public sealed class WorkerCapacityGuard(ExternalStoreAccessService stores, ExternalSubscriptionPlanService plans, IUserRepository users)
{
    /// <exception cref="PlanLimitExceededException">The store already holds the maximum number of workers.</exception>
    public async Task EnsureRoom(string storeId, CancellationToken ct)
    {
        if (await stores.OwnerOf(storeId, ct) is not { } owner) return;
        var limits = await plans.LimitsFor(owner, ct);
        PlanLimitGuard.EnsureRoom(limits, limits.MaxWorkersPerStore, await users.CountWorkersAsync(storeId), "workers");
    }
}
