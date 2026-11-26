using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Commands;

/// <summary>Creates the BASIC subscription of a user whose profile was just completed.</summary>
public record CreateSubscriptionCommand(
    UserId UserId,
    ProfileId ProfileId);
