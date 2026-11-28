namespace Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Commands;

/// <summary>
/// Command: mirror a subscription changed in Stripe (webhook customer.subscription.updated).
/// Null values mean "not present in the event" and leave the stored value unchanged.
/// </summary>
public record SyncStripeSubscriptionCommand(
    string StripeSubscriptionId,
    string? BillingCycle,
    DateTime? PeriodStart,
    DateTime? PeriodEnd,
    bool CancelAtPeriodEnd);
