using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;

namespace Hampcoders.Electrolink.API.Profiles.Domain.Repositories;

/// <summary>Repository for Profile aggregate roots.</summary>
public interface IProfileRepository : IBaseRepository<Profile, ProfileId>
{
    /// <summary>Finds a profile by the associated IAM user ID.</summary>
    Task<Profile?> FindByUserIdAsync(UserId userId);

    /// <summary>Checks if a profile exists for the given IAM user ID.</summary>
    Task<bool> ExistsByUserIdAsync(UserId userId);

    /// <summary>Checks if a DNI is already used by another profile.</summary>
    Task<bool> DniExistsAsync(Dni dni, ProfileId? excludeProfileId = null);

    /// <summary>Profile id and status of a user, for token claims.</summary>
    Task<(string ProfileId, string ProfileStatus)?> FindProfileClaimsByUserIdAsync(UserId userId);
}
