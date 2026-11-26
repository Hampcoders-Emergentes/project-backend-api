using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ReadModels;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.Profiles.Interfaces.REST.Transform;
using static Electrolink.Backend.UnitTests.Profiles.ProfilesTestData;

namespace Electrolink.Backend.UnitTests.Profiles.Interfaces.REST.Transform;

public class ProfilesCommandAssemblersTests
{
    private static readonly string Profile = Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects.ProfileId.NewProfileId().Value;

    [Fact]
    public void UpdatePersonalData_ToCommandFromResource_MapsAllFields()
    {
        // Arrange
        var resource = new UpdatePersonalDataResource("Eva", null, Phone, "St", "2", null, "Cusco", "PE", null);

        // Act
        var command = UpdatePersonalDataCommandFromResourceAssembler.ToCommandFromResource(resource, Profile, Ids.User);

        // Assert
        Assert.Equal(new UpdateProfilePersonalDataCommand(Profile, Ids.User, "Eva", null, Phone, "St", "2", null, "Cusco", "PE", null), command);
    }

    [Fact]
    public void UpdateProfilePhoto_ToCommandFromResource_MapsPhotoData()
    {
        // Act
        var command = UpdateProfilePhotoCommandFromResourceAssembler.ToCommandFromResource(Profile, Ids.User,
            new UpdateProfilePhotoResource("prov-1", "https://img/1.jpg", "png", 99));

        // Assert
        Assert.Equal(new UpdateProfilePhotoCommand(Profile, Ids.User, "prov-1", "https://img/1.jpg", "png", 99), command);
    }
}

public class ProfilesResourceAssemblersTests
{
    [Fact]
    public void MyProfile_ToResourceWithPhoto_MapsPictureUrl()
    {
        // Arrange
        var profile = Active();
        profile.UpdateProfilePhoto(ProfilePhoto.Create("https://img/me.jpg", "prov-me"));

        // Act
        var resource = MyProfileResourceFromEntityAssembler.ToResourceFromEntity(profile);

        // Assert
        Assert.Equal("https://img/me.jpg", resource.ProfilePictureUrl);
    }

    [Fact]
    public void ProfileStatus_ToResourceFromReadModel_MapsAllFields()
    {
        // Act
        var resource = ProfileStatusResourceFromReadModelAssembler.ToResourceFromReadModel(new ProfileStatusReadModel("prof-1", Ids.User, "Active", 100));

        // Assert
        Assert.Equal(new ProfileStatusResource("prof-1", Ids.User, "Active", 100), resource);
    }

    [Fact]
    public void CompleteProfile_ToCommandFromResource_MapsAllFields()
    {
        // Arrange
        var resource = new CompleteProfileResource("Ana", "Diaz", Phone, DniNumber, BirthDate, "Main", "100", "Miraflores", "Lima", "PE", "15074");

        // Act
        var command = CompleteProfileCommandFromResourceAssembler.ToCommandFromResource(resource, Ids.User);

        // Assert
        Assert.Equal(CompleteCommand(), command);
    }

    [Fact]
    public void MyProfile_ToResourceFromIncompleteProfile_LeavesPersonalDataNull()
    {
        // Arrange
        var profile = Incomplete();

        // Act
        var resource = MyProfileResourceFromEntityAssembler.ToResourceFromEntity(profile);

        // Assert
        Assert.Equal(("Incomplete", (string?)null, (string?)null), (resource.Status, resource.FirstName, resource.Dni));
    }

    [Fact]
    public void MyProfile_ToResourceFromActiveProfile_MapsPersonalData()
    {
        // Arrange
        var profile = Active();

        // Act
        var resource = MyProfileResourceFromEntityAssembler.ToResourceFromEntity(profile);

        // Assert
        Assert.Equal(("Active", "Ana", DniNumber, BirthDate, "Lima"),
            (resource.Status, resource.FirstName, resource.Dni, resource.DateOfBirth, resource.City));
    }

}
