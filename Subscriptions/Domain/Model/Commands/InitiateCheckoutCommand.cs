using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Commands;

public record InitiateCheckoutCommand(
    string ProfileId,
    string PlanType,
    string BillingCycle,
    string SuccessUrl,
    string CancelUrl);
