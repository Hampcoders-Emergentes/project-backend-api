using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Profiles.Interfaces.REST.Resources;

namespace Hampcoders.Electrolink.API.Profiles.Interfaces.REST.Transform;

public static class CompleteProfileCommandFromResourceAssembler
{
    public static CompleteProfileCommand ToCommandFromResource(CompleteProfileResource r, string userId) =>
        new(userId, r.FirstName, r.LastName, r.PhoneNumber, r.Dni, r.DateOfBirth, r.Street, r.Number, r.District, r.City,
            r.Country, r.PostalCode);
}
