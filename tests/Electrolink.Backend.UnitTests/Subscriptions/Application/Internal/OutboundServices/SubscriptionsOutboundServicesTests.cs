using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.IAM.Interfaces.ACL;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Events;
using Hampcoders.Electrolink.API.Profiles.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Application.Notifications;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Subscriptions.Application.Internal.QueryServices;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.Queries;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Repository;
using Hampcoders.Electrolink.API.Subscriptions.Domain.Services;
using Hampcoders.Electrolink.API.Subscriptions.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.Subscriptions.Interfaces.REST.Transform;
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
