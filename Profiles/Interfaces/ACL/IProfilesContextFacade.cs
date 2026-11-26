using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.Profiles.Interfaces.ACL;

/// <summary>Public ACL of Profiles &amp; Preferences for other contexts.</summary>
public interface IProfilesContextFacade
{
    /// <summary>Full name of the profile, or null when it does not exist or is incomplete.</summary>
    Task<string?> GetProfileFullNameAsync(string profileId);

    /// <summary>Phone of the profile, or null.</summary>
    Task<string?> GetProfilePhoneAsync(string profileId);

    Task<bool> ProfileExistsAsync(string profileId);

    /// <summary>Profile id and status of an IAM user, for token claims; null when the user has no profile.</summary>
    Task<(string ProfileId, string ProfileStatus)?> GetProfileClaimsAsync(string userId);
}
