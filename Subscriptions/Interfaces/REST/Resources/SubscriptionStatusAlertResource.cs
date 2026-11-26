using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.Subscriptions.Interfaces.REST.Resources;

public record SubscriptionStatusAlertResource(
    string Status,
    string PlanType,
    string GracePeriodEndsAt,
    string Message,
    string? CustomerPortalUrl);

