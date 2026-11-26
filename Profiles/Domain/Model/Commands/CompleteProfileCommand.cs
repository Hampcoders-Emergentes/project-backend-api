using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;

public record CompleteProfileCommand(
    string UserId,
    string FirstName,
    string LastName,
    string PhoneNumber,
    string Dni,
    string DateOfBirth,
    string Street,
    string Number,
    string District,
    string City,
    string Country,
    string PostalCode);
