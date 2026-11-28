using System.Net;
using Electrolink.Backend.IntegrationTests.Infrastructure;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Aggregates;
using Microsoft.EntityFrameworkCore;
using static Electrolink.Backend.IntegrationTests.Infrastructure.ApiScenarios;
using static Electrolink.Backend.IntegrationTests.Infrastructure.TestChannels;
using UserId = Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects.UserId;

namespace Electrolink.Backend.IntegrationTests.Subscriptions;

/// <summary>Subscription errors are clean 4xx codes; payments suspend and restore the profile; Stripe events of every API layout are handled.</summary>
[Collection(ApiCollection.Name)]
public sealed class SubscriptionLifecycleHttpTests(ElectroLinkApiFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Invalid_plan_requests_are_400_and_409_not_500()
    {
        var (_, token) = await ManagerAsync();

        var basic = await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/subscriptions/checkout", token,
            new { planType = "BASIC", billingCycle = "MONTHLY", successUrl = "https://example.com/ok", cancelUrl = "https://example.com/ko" },
            HttpStatusCode.BadRequest);
        Assert.Equal("PLAN_NOT_PURCHASABLE", basic.Str("errorCode"));

        var cancel = await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/subscriptions/me/cancel", token, new { reason = "Too expensive" },
            HttpStatusCode.Conflict);
        Assert.Equal("SUBSCRIPTION_STATE_CONFLICT", cancel.Str("errorCode"));
    }

    [Fact]
    public async Task Failed_payment_suspends_and_the_next_successful_payment_restores_the_profile()
    {
        var (manager, token) = await ManagerAsync();
        var stripeSubscription = await ActivatePremium(manager.UserId);

        var premium = await SendJsonAsync(_client, HttpMethod.Post, "/api/v1/subscriptions/checkout", token,
            new { planType = "PREMIUM", billingCycle = "MONTHLY", successUrl = "https://example.com/ok", cancelUrl = "https://example.com/ko" },
            HttpStatusCode.Conflict);
        Assert.Equal("SUBSCRIPTION_STATE_CONFLICT", premium.Str("errorCode"));

        // Newer Stripe API versions: the subscription id is only under parent.subscription_details.
        Assert.Equal(HttpStatusCode.OK, await PostStripeEventAsync(_client, "invoice.payment_failed", new
        {
            id = $"in_{Guid.NewGuid():N}", @object = "invoice", amount_due = 14900, currency = "pen",
            parent = new { type = "subscription_details", subscription_details = new { subscription = stripeSubscription } }
        }));
        Assert.Equal("GRACE_PERIOD", (await GetJsonAsync(_client, "/api/v1/subscriptions/me", token)).Str("status"));
        var suspended = await GetJsonAsync(_client, "/api/v1/profiles/me/status", token);
        Assert.Equal(("Suspended", 100), (suspended.Str("status"), suspended["completionPercentage"]!.GetValue<int>()));

        Assert.Equal(HttpStatusCode.OK, await PostStripeEventAsync(_client, "invoice.payment_succeeded", new
        {
            id = $"in_{Guid.NewGuid():N}", @object = "invoice", billing_reason = "subscription_cycle", subscription = stripeSubscription,
            amount_paid = 14900, currency = "pen"
        }));
        Assert.Equal("ACTIVE", (await GetJsonAsync(_client, "/api/v1/subscriptions/me", token)).Str("status"));
        Assert.Equal("Active", (await GetJsonAsync(_client, "/api/v1/profiles/me/status", token)).Str("status"));
    }

    [Fact]
    public async Task Subscription_updated_and_deleted_events_are_mirrored()
    {
        var (manager, token) = await ManagerAsync();
        var stripeSubscription = await ActivatePremium(manager.UserId);

        Assert.Equal(HttpStatusCode.OK, await PostStripeEventAsync(_client, "customer.subscription.updated", new
        {
            id = stripeSubscription, @object = "subscription", status = "active", cancel_at_period_end = true,
            items = new { data = new[] { new { current_period_start = 1795800000L, current_period_end = 1827336000L,
                price = new { recurring = new { interval = "year" } } } } }
        }));
        var updated = await GetJsonAsync(_client, "/api/v1/subscriptions/me", token);
        Assert.Equal(("CANCELLED_PENDING", true), (updated.Str("status"), updated["cancelAtPeriodEnd"]!.GetValue<bool>()));
        Assert.Equal("ANNUAL", updated.Str("billingCycle"));

        Assert.Equal(HttpStatusCode.OK, await PostStripeEventAsync(_client, "customer.subscription.deleted",
            new { id = stripeSubscription, @object = "subscription", status = "canceled" }));
        Assert.Equal("BASIC", (await GetJsonAsync(_client, "/api/v1/subscriptions/me", token)).Str("planType"));

        // A second delivery and an event for a state it does not apply to are acknowledged, not retried.
        Assert.Equal(HttpStatusCode.OK, await PostStripeEventAsync(_client, "customer.subscription.deleted",
            new { id = stripeSubscription, @object = "subscription", status = "canceled" }));
        Assert.Equal(HttpStatusCode.OK, await PostStripeEventAsync(_client, "invoice.payment_failed",
            new { id = $"in_{Guid.NewGuid():N}", subscription = stripeSubscription, amount_due = 100, currency = "pen" }));
        Assert.Equal(HttpStatusCode.OK, await PostStripeEventAsync(_client, "invoice.payment_failed",
            new { id = $"in_{Guid.NewGuid():N}", subscription = "sub_unknown_" + Guid.NewGuid().ToString("N"), amount_due = 100, currency = "pen" }));
    }

    [Fact]
    public async Task A_missing_subscription_is_recreated_on_read()
    {
        var (manager, token) = await ManagerAsync();
        await CustomerIdOf(manager.UserId);
        var id = UserId.From(manager.UserId);
        await factory.QueryDb(db => db.Set<Subscription>().Where(s => s.UserId == id).ExecuteDeleteAsync());

        var recreated = await GetJsonAsync(_client, "/api/v1/subscriptions/me", token);
        Assert.Equal(("BASIC", "ACTIVE"), (recreated.Str("planType"), recreated.Str("status")));
    }

    private async Task<(Session Manager, string Token)> ManagerAsync()
    {
        var manager = await SignUpManagerAsync(_client);
        return (manager, await CompleteProfileAsync(_client, manager.Token, CompleteProfileBody(NextDni())));
    }

    private async Task<string> ActivatePremium(string userId)
    {
        var customerId = await CustomerIdOf(userId);
        var stripeSubscription = $"sub_{Guid.NewGuid():N}";
        Assert.Equal(HttpStatusCode.OK, await PostStripeEventAsync(_client, "invoice.payment_succeeded", new
        {
            id = $"in_{Guid.NewGuid():N}", @object = "invoice", billing_reason = "subscription_create", customer = customerId,
            subscription = stripeSubscription, amount_paid = 14900, currency = "pen",
            lines = new { data = new[] { new { period = new { start = 1795800000L, end = 1798392000L }, price = new { recurring = new { interval = "month" } } } } }
        }));
        return stripeSubscription;
    }

    private async Task<string> CustomerIdOf(string userId)
    {
        var id = UserId.From(userId);
        for (var attempt = 0; attempt < 50; attempt++)
        {
            var customer = await factory.QueryDb(async db => (await db.Set<Subscription>().AsNoTracking().Where(s => s.UserId == id)
                .Select(s => s.StripeCustomerId).SingleOrDefaultAsync())?.Value);
            if (!string.IsNullOrEmpty(customer)) return customer;
            await Task.Delay(100);
        }
        throw new TimeoutException("The subscription was not created.");
    }
}
