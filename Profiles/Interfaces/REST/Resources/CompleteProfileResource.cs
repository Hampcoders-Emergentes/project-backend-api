using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using System.ComponentModel.DataAnnotations;

namespace Hampcoders.Electrolink.API.Profiles.Interfaces.REST.Resources;

/// <param name="DateOfBirth">ISO date, yyyy-MM-dd.</param>
public record CompleteProfileResource(
    [Required] string FirstName,
    [Required] string LastName,
    [Required] string PhoneNumber,
    [Required] string Dni,
    [Required] string DateOfBirth,
    [Required] string Street,
    [Required] string Number,
    [Required] string District,
    [Required] string City,
    [Required] string Country,
    [Required] string PostalCode);
