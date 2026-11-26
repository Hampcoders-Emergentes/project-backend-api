using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using System.Security.Claims;

namespace Hampcoders.Electrolink.API.Shared.Interfaces.REST;

/// <summary>
///     Extensions to extract claims from the ElectroLink JWT:
///     nameidentifier → userId (us-{guid}), emailaddress → email, profileId → prof-{guid}.
/// </summary>
public static class ClaimsPrincipalExtensions
{
    public static string GetUserId(this ClaimsPrincipal user)
        => user.FindFirstValue(ClaimTypes.NameIdentifier)
           ?? throw new UnauthorizedAccessException("userId claim not found.");

    public static string GetEmail(this ClaimsPrincipal user)
        => user.FindFirstValue(ClaimTypes.Email)
           ?? throw new UnauthorizedAccessException("email claim not found.");

    public static string GetProfileId(this ClaimsPrincipal user)
        => user.FindFirstValue("profileId")
           ?? throw new UnauthorizedAccessException("profileId claim not found.");
}
