using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Electrolink.Backend.UnitTests.TestDoubles;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Domain.Services;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Electrolink.Backend.UnitTests.Profiles;

internal static class ProfilesTestData
{
    public const string Phone = "+51987654321";
    public const string DniNumber = "12345678";
    public const string BirthDate = "1990-05-01";

    public static IProfileUniquenessChecker Unique() => new Fake<IProfileUniquenessChecker>().Object;

    public static Profile Incomplete(string userId = Ids.User)
    {
        var profile = Profile.Create(UserId.From(userId));
        profile.ClearDomainEvents();
        return profile;
    }

    private static PersonalData Personal() => PersonalData.Create("Ana", "Diaz", PhoneNumber.From(Phone),
        Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects.Dni.From(DniNumber), DateOfBirth.From(BirthDate),
        Address.Create("Main", "100", "Miraflores", "Lima", "PE", "15074"));

    /// <summary>A completed (Active) profile.</summary>
    public static Profile Active(string userId = Ids.User)
    {
        var profile = Incomplete(userId);
        profile.Complete(Personal(), Unique()).GetAwaiter().GetResult();
        profile.ClearDomainEvents();
        return profile;
    }

    public static CompleteProfileCommand CompleteCommand(string userId = Ids.User, string dni = DniNumber) => new(userId, "Ana", "Diaz",
        Phone, dni, BirthDate, "Main", "100", "Miraflores", "Lima", "PE", "15074");
}
