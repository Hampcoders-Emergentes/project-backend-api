using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Interfaces.ACL;
namespace Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;

/// <summary>Plan limits of a store owner through the Subscriptions ACL.</summary>
public sealed class ExternalSubscriptionPlanService(ISubscriptionPlanFacade plans)
{
    public Task<PlanLimits> LimitsFor(UserId owner, CancellationToken ct) => plans.LimitsFor(owner, ct);
}
