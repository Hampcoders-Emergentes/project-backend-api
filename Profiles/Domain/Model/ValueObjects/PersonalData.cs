using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;

public record PersonalData
{
    public string FirstName { get; init; }
    public string LastName { get; init; }
    public PhoneNumber PhoneNumber { get; init; }
    public Dni Dni { get; init; }
    public DateOfBirth DateOfBirth { get; init; }
    public Address Address { get; init; }

    public string FullName => $"{FirstName} {LastName}";

    private PersonalData() { }

    public static PersonalData Create(string firstName, string lastName, PhoneNumber phoneNumber, Dni dni, DateOfBirth dateOfBirth, Address address) =>
        new()
        {
            FirstName   = firstName.Trim(),
            LastName    = lastName.Trim(),
            PhoneNumber = phoneNumber,
            Dni         = dni,
            DateOfBirth = dateOfBirth,
            Address     = address
        };

    /// <summary>
    ///     Partial update: a null argument keeps the current value. Dni and DateOfBirth are never changed here.
    /// </summary>
    /// <remarks>
    ///     Every nested value object is copied (<c>with { }</c>), never shared with the current instance. EF Core maps them as
    ///     owned entities and tracks them by reference: a new <see cref="PersonalData"/> that re-used the old nested instances
    ///     would have them deleted together with the old owner, persisting NULL phone, DNI, birth date and address.
    /// </remarks>
    public PersonalData Update(string? firstName = null, string? lastName = null, PhoneNumber? phoneNumber = null, Address? address = null) =>
        this with
        {
            FirstName   = firstName?.Trim() ?? FirstName,
            LastName    = lastName?.Trim()  ?? LastName,
            PhoneNumber = (phoneNumber ?? PhoneNumber) with { },
            Dni         = Dni with { },
            DateOfBirth = DateOfBirth with { },
            Address     = (address ?? Address) with { },
        };
}