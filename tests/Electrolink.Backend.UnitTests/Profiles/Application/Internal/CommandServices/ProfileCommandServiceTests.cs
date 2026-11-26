using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.IAM.Interfaces.ACL;
using Hampcoders.Electrolink.API.Profiles.Application.Internal.CommandServices;
using Hampcoders.Electrolink.API.Profiles.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Events;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Domain.Repositories;
using Hampcoders.Electrolink.API.Profiles.Domain.Services;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Entities;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Infrastructure;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using static Electrolink.Backend.UnitTests.Profiles.ProfilesTestData;

namespace Electrolink.Backend.UnitTests.Profiles.Application.Internal.CommandServices;

public class ProfileCommandServiceTests
{
    private readonly Fake<IProfileRepository> _profiles = new();
    private readonly Fake<IFileStorageService> _storage = new();
    private readonly Fake<IOrphanedFileRepository> _orphans = new();
    private readonly Fake<IMediator> _mediator = new();
    private readonly Fake<IProfileUniquenessChecker> _uniqueness = new();

    private ProfileCommandService CreateSut() => new(_profiles.Object, _storage.Object, _orphans.Object,
        new ExternalIamService(new Fake<IIamContextFacade>().Object), new Fake<IUnitOfWork>().Object, _mediator.Object, _uniqueness.Object,
        NullLogger<ProfileCommandService>.Instance);

    private Profile GivenByUser(Profile profile)
    {
        _profiles.Returns(nameof(IProfileRepository.FindByUserIdAsync), profile);
        return profile;
    }

    private Profile GivenById(Profile profile)
    {
        _profiles.Returns(nameof(IProfileRepository.FindByIdAsync), profile);
        return profile;
    }


    [Fact]
    public async Task Handle_CreateForNewUser_PersistsIncompleteProfile()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var profile = await sut.Handle(new CreateProfileCommand(Ids.User));

        // Assert
        Assert.Equal(EProfileStatus.Incomplete, profile!.Status);
        Assert.Same(profile, _profiles.CallsTo(nameof(IProfileRepository.AddAsync)).Single().Arg<Profile>());
    }

    [Fact]
    public async Task Handle_CreateForExistingUser_ReturnsExistingProfileWithoutAdding()
    {
        // Arrange
        var existing = GivenByUser(Incomplete());
        _profiles.Returns(nameof(IProfileRepository.ExistsByUserIdAsync), true);
        var sut = CreateSut();

        // Act
        var profile = await sut.Handle(new CreateProfileCommand(Ids.User));

        // Assert
        Assert.Same(existing, profile);
        Assert.Equal(0, _profiles.CallCount(nameof(IProfileRepository.AddAsync)));
    }

    [Fact]
    public async Task Handle_CompleteWhenProfileMissing_ThrowsArgumentException()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(CompleteCommand());

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(act);
    }

    [Fact]
    public async Task Handle_Complete_ActivatesProfileAndPublishesCompletion()
    {
        // Arrange
        GivenByUser(Incomplete());
        var sut = CreateSut();

        // Act
        var profile = await sut.Handle(CompleteCommand());

        // Assert
        Assert.Equal((EProfileStatus.Active, "Ana Diaz"), (profile.Status, profile.PersonalData!.FullName));
        Assert.IsType<ProfileCompletedEvent>(_mediator.Calls.Single().Args[0]);
    }

    [Fact]
    public async Task Handle_CompleteWithInvalidDni_ThrowsInvalidDniException()
    {
        // Arrange
        GivenByUser(Incomplete());
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(CompleteCommand(dni: "123"));

        // Assert
        await Assert.ThrowsAsync<InvalidDniException>(act);
    }

    [Fact]
    public async Task Handle_CompleteWithDuplicateDni_PropagatesUniquenessFailure()
    {
        // Arrange
        GivenByUser(Incomplete());
        _uniqueness.Throws(nameof(IProfileUniquenessChecker.EnsureDniIsUniqueAsync), new InvalidOperationException("DNI already registered"));
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(CompleteCommand());

        // Assert
        await Assert.ThrowsAsync<InvalidOperationException>(act);
    }

    [Fact]
    public async Task Handle_CompleteAlreadyActiveProfile_ThrowsInvalidProfileStatusException()
    {
        // Arrange
        GivenByUser(Active());
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(CompleteCommand());

        // Assert
        await Assert.ThrowsAsync<InvalidProfileStatusException>(act);
    }

    [Fact]
    public async Task Handle_UpdatePersonalDataByAnotherUser_ThrowsUnauthorizedProfileAccessException()
    {
        // Arrange
        var profile = GivenById(Active());
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(new UpdateProfilePersonalDataCommand(profile.ProfileId.Value, Ids.OtherUser, "Eva", null, null, null, null,
            null, null, null, null));

        // Assert
        await Assert.ThrowsAsync<UnauthorizedProfileAccessException>(act);
    }

    [Fact]
    public async Task Handle_UpdatePersonalDataWithPartialAddress_KeepsOtherAddressFields()
    {
        // Arrange
        var profile = GivenById(Active());
        var sut = CreateSut();

        // Act
        var result = await sut.Handle(new UpdateProfilePersonalDataCommand(profile.ProfileId.Value, Ids.User, "Eva", null, null, null, null,
            null, "Cusco", null, null));

        // Assert
        Assert.Equal(("Eva", "Cusco", "Main"), (result.PersonalData!.FirstName, result.PersonalData.Address.City, result.PersonalData.Address.Street));
    }

    [Fact]
    public async Task Handle_UpdatePersonalDataWhenProfileMissing_ThrowsArgumentException()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(new UpdateProfilePersonalDataCommand(ProfileId.NewProfileId().Value, Ids.User, "Eva", null, null, null,
            null, null, null, null, null));

        // Assert
        await Assert.ThrowsAsync<ArgumentException>(act);
    }

    [Fact]
    public async Task Handle_UploadProfilePicture_StoresUploadedPhoto()
    {
        // Arrange
        var profile = GivenById(Active());
        _storage.Returns(nameof(IFileStorageService.UploadProfilePhotoAsync), new FileUploadResult("https://img/a.jpg", "prov-a", "jpg", 10));
        var sut = CreateSut();

        // Act
        var result = await sut.Handle(new UploadProfilePictureCommand(profile.ProfileId.Value, Ids.User, new MemoryStream([1]), "a.jpg"));

        // Assert
        Assert.Equal(("https://img/a.jpg", "prov-a"), (result.Photo!.PublicUrl, result.Photo.ProviderId));
    }

    [Fact]
    public async Task Handle_GetPhotoUploadUrl_ReturnsSignedUploadForOwner()
    {
        // Arrange
        var profile = GivenById(Active());
        var signed = new SignedUploadData("https://upload", "sig", 1, "key");
        _storage.Returns(nameof(IFileStorageService.GetSignedUploadUrlForProfileAsync), signed);
        var sut = CreateSut();

        // Act
        var result = await sut.Handle(new GetProfilePhotoUploadUrlCommand(profile.ProfileId.Value, Ids.User));

        // Assert
        Assert.Same(signed, result);
    }

    [Fact]
    public async Task Handle_UpdatePhotoWhenPreviousPhotoExists_DeletesPreviousPhoto()
    {
        // Arrange
        var profile = GivenById(Active());
        profile.UpdateProfilePhoto(ProfilePhoto.Create("https://img/old.jpg", "prov-old"));
        var sut = CreateSut();

        // Act
        var result = await sut.Handle(new UpdateProfilePhotoCommand(profile.ProfileId.Value, Ids.User, "prov-new", "https://img/new.jpg", "jpg", 5));

        // Assert
        Assert.Equal("prov-new", result.Photo!.ProviderId);
        Assert.Equal("prov-old", _storage.CallsTo(nameof(IFileStorageService.DeleteProfilePhotoAsync)).Single().Arg<string>(1));
    }

    [Fact]
    public async Task Handle_UpdatePhotoWhenStorageFails_SchedulesOrphanCleanupAndRethrows()
    {
        // Arrange
        var profile = GivenById(Active());
        profile.UpdateProfilePhoto(ProfilePhoto.Create("https://img/old.jpg", "prov-old"));
        _storage.Throws(nameof(IFileStorageService.DeleteProfilePhotoAsync), new HttpRequestException("cdn down"));
        var sut = CreateSut();

        // Act
        var act = () => sut.Handle(new UpdateProfilePhotoCommand(profile.ProfileId.Value, Ids.User, "prov-new", "https://img/new.jpg", "jpg", 5));

        // Assert
        await Assert.ThrowsAsync<HttpRequestException>(act);
        Assert.Equal("prov-new", _orphans.Calls.Single().Arg<OrphanedFileDeletion>().ProviderId);
    }

    [Fact]
    public async Task Handle_RemovePhotoWhenDeletionFails_SchedulesOrphanCleanup()
    {
        // Arrange
        var profile = GivenById(Active());
        profile.UpdateProfilePhoto(ProfilePhoto.Create("https://img/old.jpg", "prov-old"));
        _storage.Throws(nameof(IFileStorageService.DeleteProfilePhotoAsync), new HttpRequestException("cdn down"));
        var sut = CreateSut();

        // Act
        await sut.Handle(new RemoveProfilePhotoCommand(profile.ProfileId.Value, Ids.User));

        // Assert
        Assert.Null(profile.Photo);
        Assert.Equal("prov-old", _orphans.Calls.Single().Arg<OrphanedFileDeletion>().ProviderId);
    }

    [Fact]
    public async Task Handle_RemovePhotoWithoutPhoto_DoesNotCallStorage()
    {
        // Arrange
        var profile = GivenById(Active());
        var sut = CreateSut();

        // Act
        await sut.Handle(new RemoveProfilePhotoCommand(profile.ProfileId.Value, Ids.User));

        // Assert
        Assert.Empty(_storage.Calls);
    }

    [Fact]
    public async Task Handle_DeactivateActiveProfile_MarksDeactivated()
    {
        // Arrange
        var profile = GivenById(Active());
        var sut = CreateSut();

        // Act
        await sut.Handle(new DeactivateProfileCommand(profile.ProfileId.Value, Ids.User, "moving"));

        // Assert
        Assert.Equal(EProfileStatus.Deactivated, profile.Status);
    }

    [Fact]
    public async Task Handle_ReactivateDeactivatedProfile_MarksActive()
    {
        // Arrange
        var profile = GivenById(Active());
        profile.Deactivate();
        var sut = CreateSut();

        // Act
        await sut.Handle(new ReactivateProfileCommand(profile.ProfileId.Value, Ids.User));

        // Assert
        Assert.Equal(EProfileStatus.Active, profile.Status);
    }
}
