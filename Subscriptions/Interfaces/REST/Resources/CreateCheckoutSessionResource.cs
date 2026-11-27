namespace Hampcoders.Electrolink.API.Subscriptions.Interfaces.REST.Resources;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// Resource to create a Stripe Checkout session.
/// </summary>
public record CreateCheckoutSessionResource(
    [Required] string PriceId,
    [Required, Url] string SuccessUrl,
    [Required, Url] string CancelUrl,
    int? TrialPeriodDays = null
);