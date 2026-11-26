using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;

namespace Electrolink.Backend.UnitTests.Subscriptions;

internal static class SubscriptionsTestData
{
    public const string Customer = "cus_1";
    public const string StripeSubscription = "sub_1";
    public static readonly ProfileId Profile = ProfileId.From("prof-1");

    public static Subscription Basic()
    {
        var subscription = Subscription.Initialize(UserId.From(Ids.User), Profile, StripeCustomerId.From(Customer));
        subscription.ClearDomainEvents();
        return subscription;
    }

    public static Subscription Premium()
    {
        var subscription = Basic();
        subscription.Activate(StripeSubscriptionId.From(StripeSubscription), BillingCycle.Monthly,
            BillingPeriod.Of(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(29)));
        subscription.ClearDomainEvents();
        return subscription;
    }

    public static Subscription InGracePeriod()
    {
        var subscription = Premium();
        subscription.StartGracePeriod(StripeInvoiceId.From("in_fail"), DateTime.UtcNow);
        subscription.ClearDomainEvents();
        return subscription;
    }

}
