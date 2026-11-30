using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Queries;

namespace Hampcoders.Electrolink.API.Subscriptions.Domain.Services;

public interface ISubscriptionQueryService
{
    Task<Subscription> Handle(GetMySubscriptionQuery query);
    Task<IEnumerable<PaymentRecord>> Handle(GetPaymentHistoryQuery query);
    /// <summary>Number of payment records of the profile's subscription (total of the paginated history).</summary>
    Task<int> CountPaymentHistory(string profileId);
    Task<Subscription?> Handle(GetSubscriptionStatusAlertQuery query);
    Task<Subscription?> Handle(GetSubscriptionByStripeCustomerIdQuery query);
}
