using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Events;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.EventHandlers;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Services;

namespace Electrolink.Backend.UnitTests.Subscriptions.Application.Internal.EventHandlers;

public class SubscriptionsEventHandlersTests
{
    private readonly Fake<ISubscriptionCommandService> _commands = new();

    [Fact]
    public async Task ProfileCompletedHandle_WithEvent_CreatesSubscriptionForProfile()
    {
        // Arrange
        var sut = new ProfileCompletedEventHandler(_commands.Object);

        // Act
        await sut.Handle(new ProfileCompletedEvent("prof-1", Ids.User, DateTime.UtcNow), CancellationToken.None);

        // Assert
        Assert.Equal(new CreateSubscriptionCommand(UserId.From(Ids.User), ProfileId.From("prof-1")), _commands.Calls.Single().Args[0]);
    }
}
