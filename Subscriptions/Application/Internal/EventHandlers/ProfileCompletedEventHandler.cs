using Hampcoders.Electrolink.API.Profiles.Domain.Model.Events;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Services;
using MediatR;

namespace Hampcoders.Electrolink.API.Subscriptions.Application.Internal.EventHandlers;

/// <summary>Every completed profile starts on the BASIC plan.</summary>
public class ProfileCompletedEventHandler(ISubscriptionCommandService commandService)
    : INotificationHandler<ProfileCompletedEvent>
{
    public Task Handle(ProfileCompletedEvent notification, CancellationToken cancellationToken) =>
        commandService.Handle(new CreateSubscriptionCommand(
            UserId: UserId.From(notification.UserId),
            ProfileId: ProfileId.From(notification.ProfileId)));
}
