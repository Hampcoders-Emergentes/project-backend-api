using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Repository;

namespace Hampcoders.Electrolink.API.Subscriptions.Interfaces.ACL;

/// <summary>Public ACL of Subscriptions: plan limits of a store owner, enforced by Store Assets and IoT Devices.</summary>
public interface ISubscriptionPlanFacade
{
    /// <summary>Limits of the owner's current plan (BASIC when the owner has no subscription).</summary>
    Task<PlanLimits> LimitsFor(UserId owner, CancellationToken ct);
}

public sealed class SubscriptionPlanFacade(ISubscriptionRepository subscriptions) : ISubscriptionPlanFacade
{
    public async Task<PlanLimits> LimitsFor(UserId owner, CancellationToken ct) =>
        await subscriptions.FindByUserIdAsync(owner.Value) is { } s ? PlanCatalog.For(s.PlanType) : PlanCatalog.Basic;
}

public static class PlanLimitGuard
{
    /// <exception cref="PlanLimitExceededException">current already reaches the limit.</exception>
    public static void EnsureRoom(PlanLimits limits, int? limit, int current, string resource)
    {
        if (limit is { } max && current >= max) throw new PlanLimitExceededException(limits.Plan, resource, max);
    }
}
