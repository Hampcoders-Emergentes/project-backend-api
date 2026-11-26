using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Interfaces.REST.Resources;

namespace Hampcoders.Electrolink.API.Profiles.Interfaces.REST.Transform;

public static class MyProfileResourceFromEntityAssembler
{
    public static MyProfileResource ToResourceFromEntity(Profile entity) =>
        new(
            ProfileId: entity.ProfileId.Value,
            UserId: entity.UserId.Value,
            Status: entity.Status.ToString(),
            ProfilePictureUrl: entity.Photo?.PublicUrl,
            FirstName: entity.PersonalData?.FirstName,
            LastName: entity.PersonalData?.LastName,
            PhoneNumber: entity.PersonalData?.PhoneNumber.Value,
            Dni: entity.PersonalData?.Dni.Value,
            DateOfBirth: entity.PersonalData?.DateOfBirth.Value.ToString("yyyy-MM-dd"),
            Street: entity.PersonalData?.Address?.Street,
            District: entity.PersonalData?.Address?.District,
            City: entity.PersonalData?.Address?.City,
            Country: entity.PersonalData?.Address?.Country,
            PostalCode: entity.PersonalData?.Address?.PostalCode);
}
