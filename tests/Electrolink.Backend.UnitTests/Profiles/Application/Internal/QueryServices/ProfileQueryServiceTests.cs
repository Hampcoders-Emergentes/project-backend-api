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

namespace Electrolink.Backend.UnitTests.Profiles.Application.Internal.QueryServices;

public class ProfileQueryServiceTests
{
    private readonly Fake<IProfileRepository> _profiles = new();

    [Fact]
    public async Task Handle_GetById_ReturnsRepositoryProfile()
    {
        // Arrange
        var profile = Active();
        _profiles.Returns(nameof(IProfileRepository.FindByIdAsync), profile);
        var sut = new ProfileQueryService(_profiles.Object);

        // Act
        var result = await sut.Handle(new GetProfileByIdQuery(profile.ProfileId.Value));

        // Assert
        Assert.Same(profile, result);
    }

    [Fact]
    public async Task Handle_GetMyProfile_LooksUpByUser()
    {
        // Arrange
        var profile = Active();
        _profiles.Returns(nameof(IProfileRepository.FindByUserIdAsync), profile);
        var sut = new ProfileQueryService(_profiles.Object);

        // Act
        var result = await sut.Handle(new GetMyProfileQuery(Ids.User));

        // Assert
        Assert.Same(profile, result);
    }

    [Fact]
    public async Task Handle_GetStatusWithoutProfile_ReturnsNull()
    {
        // Arrange
        var sut = new ProfileQueryService(_profiles.Object);

        // Act
        var result = await sut.Handle(new GetProfileStatusQuery(Ids.User));

        // Assert
        Assert.Null(result);
    }

    [Theory]
    [InlineData(false, 50)]
    [InlineData(true, 100)]
    public async Task Handle_GetStatus_ReportsCompletionPercentageByStatus(bool completed, int expected)
    {
        // Arrange
        _profiles.Returns(nameof(IProfileRepository.FindByUserIdAsync), completed ? Active() : Incomplete());
        var sut = new ProfileQueryService(_profiles.Object);

        // Act
        var result = await sut.Handle(new GetProfileStatusQuery(Ids.User));

        // Assert
        Assert.Equal(expected, result!.CompletionPercentage);
    }


    [Fact]
    public async Task Handle_GetClaims_ReturnsRepositoryClaims()
    {
        // Arrange
        var claims = ((string ProfileId, string ProfileStatus)?)("prof-1", "Active");
        _profiles.Returns(nameof(IProfileRepository.FindProfileClaimsByUserIdAsync), claims);
        var sut = new ProfileQueryService(_profiles.Object);

        // Act
        var result = await sut.Handle(new GetProfileClaimsQuery(Ids.User));

        // Assert
        Assert.Equal(claims, result);
    }
}
