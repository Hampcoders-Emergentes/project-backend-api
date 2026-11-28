using Hampcoders.Electrolink.API.Profiles.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Application.Internal.EventHandler;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Events;

namespace Hampcoders.Electrolink.API.Profiles.Application.Internal.EventHandlers;

/// <summary>
///     invoice.payment_succeeded (renewal or first activation) restores a profile that a failed payment had suspended.
/// </summary>
public class PaymentSucceededEventHandler(IProfileRepository profileRepository, IUnitOfWork unitOfWork,
    ILogger<PaymentSucceededEventHandler> logger) : IEventHandler<PaymentProcessedEvent>, IEventHandler<SubscriptionActivatedEvent>
{
    public Task Handle(PaymentProcessedEvent @event, CancellationToken cancellationToken) => Restore(@event.UserId);

    public Task Handle(SubscriptionActivatedEvent @event, CancellationToken cancellationToken) => Restore(@event.UserId);

    private async Task Restore(string userId)
    {
        var profile = await profileRepository.FindByUserIdAsync(UserId.From(userId));
        if (profile is null || !profile.RestoreAfterPayment()) return;
        profileRepository.Update(profile);
        await unitOfWork.CompleteAsync();
        logger.LogInformation("[Profiles] Profile {ProfileId} restored to Active after a successful payment", profile.ProfileId.Value);
    }
}
