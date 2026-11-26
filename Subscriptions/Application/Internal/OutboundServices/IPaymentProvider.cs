using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.Subscriptions.Application.Internal.OutboundServices;

public record ExternalCustomerId(string Value);
public record CheckoutSessionResult(string SessionId, string CheckoutUrl);
public record ProviderSubscriptionStatus(
    string Status,
    DateTime? CurrentPeriodEnd,
    DateTime? CanceledAt,
    bool CancelAtPeriodEnd
);
public record CustomerPortalUrl(string Url);
public record WebhookEvent(
    string EventId,
    string EventType,
    string? SubscriptionId,
    string? CustomerId,
    string? PaymentIntentId,
    string RawJson
);

public interface IPaymentProvider
{
    Task<ExternalCustomerId> CreateCustomerAsync(
        string email,
        string name,
        IReadOnlyDictionary<string, string>? metadata = null);

    Task<CheckoutSessionResult> CreateCheckoutSessionAsync(
        ExternalCustomerId customerId,
        string priceId,
        string successUrl,
        string cancelUrl,
        IReadOnlyDictionary<string, string>? metadata = null);


    Task CancelSubscriptionAsync(string externalSubscriptionId, bool cancelAtPeriodEnd);

    Task<ProviderSubscriptionStatus> GetSubscriptionStatusAsync(string externalSubscriptionId);


    Task<CustomerPortalUrl> OpenCustomerPortalAsync(ExternalCustomerId customerId, string returnUrl);

    Task<WebhookEvent> ValidateWebhookSignatureAsync(string payload, string signature, string secret);
}
