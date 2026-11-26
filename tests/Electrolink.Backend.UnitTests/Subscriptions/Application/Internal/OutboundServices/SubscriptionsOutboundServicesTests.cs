using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.IAM.Interfaces.ACL;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.OutboundServices;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static Electrolink.Backend.UnitTests.Subscriptions.SubscriptionsTestData;
using Money = Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects.Money;
using IContactRequestRepository = Hampcoders.Electrolink.API.Subscriptions.Domain.Repository.IContactRequestRepository;

namespace Electrolink.Backend.UnitTests.Subscriptions.Application.Internal.OutboundServices;

public class SubscriptionsOutboundServicesTests
{
    [Fact]
    public async Task ExternalIamService_GetUserEmailAsync_ReturnsIamEmail()
    {
        // Arrange
        var iam = new Fake<IIamContextFacade>().Returns(nameof(IIamContextFacade.FetchEmailByUserId), "ana@electrolink.pe");
        var sut = new ExternalIamService(iam.Object);

        // Act
        var result = await sut.GetUserEmailAsync(Ids.User);

        // Assert
        Assert.Equal("ana@electrolink.pe", result);
    }

    [Fact]
    public async Task ExternalIamService_UserExistsAsync_ReturnsIamResult()
    {
        // Arrange
        var iam = new Fake<IIamContextFacade>().Returns(nameof(IIamContextFacade.UserExistsAsync), true);
        var sut = new ExternalIamService(iam.Object);

        // Act
        var result = await sut.UserExistsAsync(Ids.User);

        // Assert
        Assert.True(result);
    }
}
