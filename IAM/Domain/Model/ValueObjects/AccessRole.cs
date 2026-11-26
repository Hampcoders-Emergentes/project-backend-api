namespace Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;

/// <summary>
///     Platform roles. ElectroLink has two store roles: Manager (web, email + password) and Worker (mobile, DNI + PIN,
///     provisioned by a manager for one store). Admin/SuperAdmin exist only for system administration and seeding.
///     External maintenance technicians are reference data, never platform users.
/// </summary>
public enum AccessRole
{
    Manager,
    Worker,
    Admin,
    SuperAdmin
}
