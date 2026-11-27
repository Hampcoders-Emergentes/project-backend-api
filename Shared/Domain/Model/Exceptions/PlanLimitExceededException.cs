namespace Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;

/// <summary>The subscription plan of the store owner does not allow more resources of this kind (HTTP 409 PLAN_LIMIT_REACHED).</summary>
public sealed class PlanLimitExceededException(string plan, string resource, int limit)
    : Exception($"The {plan} plan allows at most {limit} {resource}. Upgrade the plan to add more."), ICodedError
{
    public string Plan { get; } = plan;
    public string Resource { get; } = resource;
    public int Limit { get; } = limit;
    public string ErrorCode => ErrorCodes.PlanLimitReached;
}
