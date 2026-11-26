using System.Net;
using System.Text;
using System.Text.Json;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Events;
using Hampcoders.Electrolink.API.IAM.Interfaces.ACL;
using Hampcoders.Electrolink.API.Profiles.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.Profiles.Application.Internal.EventHandlers;
using Hampcoders.Electrolink.API.Profiles.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Profiles.Application.Internal.QueryServices;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Queries;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Domain.Repositories;
using Hampcoders.Electrolink.API.Profiles.Domain.Services;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Events;
using MediatR;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static Electrolink.Backend.UnitTests.Profiles.ProfilesTestData;

namespace Electrolink.Backend.UnitTests.Profiles.Application.Internal.EventHandlers;

public class ProfilesEventHandlersTests
{
    private readonly Fake<IProfileRepository> _profiles = new();

    private Profile GivenByUser(Profile profile)
    {
        _profiles.Returns(nameof(IProfileRepository.FindByUserIdAsync), profile);
        return profile;
    }

    [Fact]
    public async Task PaymentFailedHandle_ForActiveProfile_SuspendsProfile()
    {
        // Arrange
        var profile = GivenByUser(Active());
        var sut = new PaymentFailedEventHandler(_profiles.Object, new Fake<IUnitOfWork>().Object, new Fake<IMediator>().Object,
            NullLogger<PaymentFailedEventHandler>.Instance);

        // Act
        await sut.Handle(new PaymentFailedEvent("sub-1", Ids.User, profile.ProfileId.Value, "inv-1", DateTime.UtcNow), CancellationToken.None);

        // Assert
        Assert.Equal(EProfileStatus.Suspended, profile.Status);
    }

    [Fact]
    public async Task PaymentFailedHandle_ForIncompleteProfile_LeavesStatusUnchanged()
    {
        // Arrange
        var profile = GivenByUser(Incomplete());
        var sut = new PaymentFailedEventHandler(_profiles.Object, new Fake<IUnitOfWork>().Object, new Fake<IMediator>().Object,
            NullLogger<PaymentFailedEventHandler>.Instance);

        // Act
        await sut.Handle(new PaymentFailedEvent("sub-1", Ids.User, profile.ProfileId.Value, "inv-1", DateTime.UtcNow), CancellationToken.None);

        // Assert
        Assert.Equal(EProfileStatus.Incomplete, profile.Status);
    }

    [Fact]
    public async Task UserRegisteredHandle_WithEvent_CreatesProfileForUser()
    {
        // Arrange
        var commands = new Fake<IProfileCommandService>();
        var sut = new UserRegisteredEventHandler(commands.Object, NullLogger<UserRegisteredEventHandler>.Instance);

        // Act
        await sut.Handle(new UserRegisteredEvent(Ids.User, "ana@electrolink.pe", DateTime.UtcNow, "User"), CancellationToken.None);

        // Assert
        Assert.Equal(new CreateProfileCommand(Ids.User), commands.Calls.Single().Arg<CreateProfileCommand>());
    }
}
