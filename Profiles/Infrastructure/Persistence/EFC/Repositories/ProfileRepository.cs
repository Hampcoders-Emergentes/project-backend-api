using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.Profiles.Infrastructure.Persistence.EFC.Repositories;

public class ProfileRepository(ElectroLinkDbContext context)
    : BaseRepository<Profile, ProfileId>(context), IProfileRepository
{
    public async Task<(string ProfileId, string ProfileStatus)?> FindProfileClaimsByUserIdAsync(UserId userId)
    {
        var result = await Context.Set<Profile>()
            .Where(p => p.UserId == userId)
            .Select(p => new { ProfileId = p.ProfileId.Value, p.Status })
            .FirstOrDefaultAsync();
        return result == null ? null : (result.ProfileId, result.Status.ToString());
    }

    public Task<bool> ExistsByUserIdAsync(UserId userId) =>
        Context.Set<Profile>().AnyAsync(p => p.UserId == userId);

    public Task<bool> DniExistsAsync(Dni dni, ProfileId? excludeProfileId = null) =>
        Context.Set<Profile>().AnyAsync(p => p.PersonalData != null && p.PersonalData.Dni == dni
                                             && (excludeProfileId == null || p.ProfileId != excludeProfileId));

    public override Task<Profile?> FindByIdAsync(ProfileId id) =>
        Context.Set<Profile>().FirstOrDefaultAsync(p => p.ProfileId == id);

    public Task<Profile?> FindByUserIdAsync(UserId userId) =>
        Context.Set<Profile>().FirstOrDefaultAsync(p => p.UserId == userId);
}
