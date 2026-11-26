using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Queries;

public record GetSubscriptionByStripeCustomerIdQuery(string StripeCustomerId);
