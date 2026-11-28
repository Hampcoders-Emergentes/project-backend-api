using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
using Microsoft.Extensions.Configuration;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;

namespace Hampcoders.Electrolink.API.Subscriptions.Domain.Services;

/// <summary>Stripe price of a paid plan: Stripe:Prices:{Plan}{Cycle}, e.g. Stripe:Prices:PremiumMonthly.</summary>
public class SubscriptionPlanPriceResolver(IConfiguration configuration)
{
    public string ResolvePriceId(PlanType planType, BillingCycle billingCycle)
    {
        if (planType.IsBasic)
            throw new FieldValidationException("planType", ErrorCodes.FieldInvalid, "The BASIC plan is free and cannot be bought.", ErrorCodes.PlanNotPurchasable);
        if (planType.IsEnterprise)
            throw new FieldValidationException("planType", ErrorCodes.FieldInvalid, "Enterprise plans are contracted through sales (POST /api/v1/contact-requests).", ErrorCodes.PlanNotPurchasable);

        var cycle = billingCycle.Value switch
        {
            EBillingCycle.Monthly => "Monthly",
            EBillingCycle.Annual => "Annual",
            _ => throw new ArgumentException("Invalid billing cycle.")
        };
        return ConfiguredPrice($"Stripe:Prices:{planType.Value}{cycle}");
    }

    // appsettings declares every key, so an empty value means "not configured" rather than a price to send to Stripe.
    private string ConfiguredPrice(string key)
    {
        var priceId = configuration[key];
        return string.IsNullOrWhiteSpace(priceId)
            ? throw new ServiceNotConfiguredException($"Stripe price is not configured for key '{key}'.")
            : priceId;
    }
}
