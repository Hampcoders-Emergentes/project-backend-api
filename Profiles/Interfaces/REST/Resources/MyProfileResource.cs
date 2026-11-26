using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.Profiles.Interfaces.REST.Resources;

public record MyProfileResource(
    string ProfileId,
    string UserId,
    string Status,
    string? ProfilePictureUrl,
    string? FirstName,
    string? LastName,
    string? PhoneNumber,
    string? Dni,
    string? DateOfBirth,
    string? Street,
    string? District,
    string? City,
    string? Country,
    string? PostalCode);
