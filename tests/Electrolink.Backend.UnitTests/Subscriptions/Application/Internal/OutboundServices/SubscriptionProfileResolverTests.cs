using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.Profiles.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.OutboundServices;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static Electrolink.Backend.UnitTests.Subscriptions.SubscriptionsTestData;
using Money = Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects.Money;
using IContactRequestRepository = Hampcoders.Electrolink.API.Subscriptions.Domain.Repository.IContactRequestRepository;

namespace Electrolink.Backend.UnitTests.Subscriptions.Application.Internal.OutboundServices;

public class SubscriptionProfileResolverTests
{
    private static Fake<IProfilesContextFacade> Profiles(string status = "Active") => new Fake<IProfilesContextFacade>()
        .Returns(nameof(IProfilesContextFacade.GetProfileClaimsAsync), ((string ProfileId, string ProfileStatus)?)("prof-1", status));

    [Fact]
    public async Task ResolveProfileFullNameAsync_WithClaims_ReturnsProfileName()
    {
        // Arrange
        var profiles = Profiles().Returns(nameof(IProfilesContextFacade.GetProfileFullNameAsync), "Ana Diaz");
        var sut = new SubscriptionProfileResolver(profiles.Object);

        // Act
        var result = await sut.ResolveProfileFullNameAsync(Ids.User);

        // Assert
        Assert.Equal("Ana Diaz", result);
    }

    [Theory]
    [InlineData("Active", "prof-1")]
    [InlineData("Suspended", "prof-1")]
    [InlineData("Incomplete", null)]
    public async Task ResolveSubscriptionProfileIdAsync_ByProfileStatus_ReturnsIdOnlyForBillableProfiles(string status, string? expected)
    {
        // Arrange
        var sut = new SubscriptionProfileResolver(Profiles(status).Object);

        // Act
        var result = await sut.ResolveSubscriptionProfileIdAsync(Ids.User);

        // Assert
        Assert.Equal(expected, result);
    }
}
