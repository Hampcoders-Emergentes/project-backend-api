using Hampcoders.Electrolink.API.Subscriptions.Infrastructure.PaymentGateway;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.QueryServices;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Repository;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Services;
using Hampcoders.Electrolink.API.Subscriptions.Infrastructure.BackgroundServices;
using Hampcoders.Electrolink.API.Subscriptions.Infrastructure.PaymentGateway.StripeProvider;
using Hampcoders.Electrolink.API.Subscriptions.Infrastructure.Persistence.EFC.Repositories;
using Hampcoders.Electrolink.API.Subscriptions.Interfaces.ACL;
using Microsoft.AspNetCore.RateLimiting;

namespace Hampcoders.Electrolink.API.Subscriptions.Infrastructure.Interfaces.ASP.Configuration.Extensions;

public static class WebApplicationBuilderExtensions
{
    /// <summary>Per-IP limit of the public demo request form.</summary>
    public const string ContactFormRateLimit = "contact-form";

    public static void AddSubscriptionServices(this WebApplicationBuilder builder)
    {
        // Demo requests from prospective customers (public form).
        builder.Services.Configure<DemoRequestSettings>(builder.Configuration.GetSection("Subscriptions:DemoRequests"));
        builder.Services.AddScoped<IContactRequestRepository, ContactRequestRepository>();
        builder.Services.AddScoped<ContactRequestCommandService>();
        builder.Services.AddScoped<ContactRequestQueryService>();
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(ContactFormRateLimit, context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
        });

        // Payment gateway: Stripe, or a null provider when ExternalProviders:Payment=disabled.
        var paymentProvider = builder.Configuration["ExternalProviders:Payment"] ?? "stripe";
        switch (paymentProvider.ToLowerInvariant())
        {
            case "stripe":
                builder.Services.Configure<StripeSettings>(builder.Configuration.GetSection("Stripe"));
                builder.Services.AddScoped<IPaymentProvider, StripePaymentProvider>();
                break;
            case "disabled":
                builder.Services.AddScoped<IPaymentProvider, Hampcoders.Electrolink.API.Subscriptions.Infrastructure.PaymentGateway.NullPaymentProvider>();
                break;
            default:
                throw new InvalidOperationException($"Unknown payment provider: '{paymentProvider}'. Supported: stripe, disabled");
        }

        builder.Services.AddScoped<SubscriptionPlanPriceResolver>();
        builder.Services.Configure<SubscriptionSettings>(builder.Configuration.GetSection("Stripe"));

        builder.Services.AddScoped<ISubscriptionRepository, SubscriptionRepository>();
        builder.Services.AddScoped<Hampcoders.Electrolink.API.Subscriptions.Interfaces.ACL.ISubscriptionPlanFacade, Hampcoders.Electrolink.API.Subscriptions.Interfaces.ACL.SubscriptionPlanFacade>();
        builder.Services.Configure<Hampcoders.Electrolink.API.Subscriptions.Interfaces.REST.PlanPricingSettings>(builder.Configuration.GetSection("Subscriptions:Plans"));
        builder.Services.AddScoped<IWebhookEventInbox, WebhookEventInbox>();

        builder.Services.AddScoped<ISubscriptionCommandService, SubscriptionCommandService>();
        builder.Services.AddScoped<ISubscriptionQueryService, SubscriptionQueryService>();
        builder.Services.AddScoped<ExternalIamService>();

        builder.Services.AddScoped<ISubscriptionProfileResolver, SubscriptionProfileResolver>();

        builder.Services.AddHostedService<GracePeriodExpirationJob>();
    }
}