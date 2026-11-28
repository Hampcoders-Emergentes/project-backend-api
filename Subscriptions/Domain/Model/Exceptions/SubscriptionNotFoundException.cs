using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;

namespace Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Exceptions;

/// <summary>No subscription matches the profile, user or Stripe identifier. Answered as 404 SUBSCRIPTION_NOT_FOUND.</summary>
public sealed class SubscriptionNotFoundException(string message) : KeyNotFoundException(message), ICodedError
{
    public const string Code = "SUBSCRIPTION_NOT_FOUND";
    public string ErrorCode => Code;
}
