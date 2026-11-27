using System.Text.Json;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Subscriptions.Infrastructure.PaymentGateway;

namespace Electrolink.Backend.IntegrationTests.Infrastructure;

/// <summary>
///     The disabled (null) provider, except that Stripe webhooks carrying <see cref="Signature"/> are accepted and parsed from the
///     payload (event id and type), so tests can drive the real webhook controller without Stripe.
/// </summary>
public sealed class TestPaymentProvider : IPaymentProvider
{
    public const string Signature = "t=1,v1=integration-test";
    private readonly NullPaymentProvider _inner = new();

    public Task<ExternalCustomerId> CreateCustomerAsync(string email, string name, IReadOnlyDictionary<string, string>? metadata = null) =>
        _inner.CreateCustomerAsync(email, name, metadata);

    public Task<CheckoutSessionResult> CreateCheckoutSessionAsync(ExternalCustomerId customerId, string priceId, string successUrl,
        string cancelUrl, IReadOnlyDictionary<string, string>? metadata = null) =>
        _inner.CreateCheckoutSessionAsync(customerId, priceId, successUrl, cancelUrl, metadata);

    public Task CancelSubscriptionAsync(string externalSubscriptionId, bool cancelAtPeriodEnd) =>
        _inner.CancelSubscriptionAsync(externalSubscriptionId, cancelAtPeriodEnd);

    public Task<ProviderSubscriptionStatus> GetSubscriptionStatusAsync(string externalSubscriptionId) =>
        _inner.GetSubscriptionStatusAsync(externalSubscriptionId);

    public Task<CustomerPortalUrl> OpenCustomerPortalAsync(ExternalCustomerId customerId, string returnUrl) =>
        _inner.OpenCustomerPortalAsync(customerId, returnUrl);

    public Task<WebhookEvent> ValidateWebhookSignatureAsync(string payload, string signature, string secret)
    {
        if (signature != Signature || secret != ElectroLinkApiFactory.StripeWebhookSecret)
            throw new PaymentProviderException("test", "Invalid test signature.");
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        return Task.FromResult(new WebhookEvent(root.GetProperty("id").GetString()!, root.GetProperty("type").GetString()!,
            null, null, null, payload));
    }
}
