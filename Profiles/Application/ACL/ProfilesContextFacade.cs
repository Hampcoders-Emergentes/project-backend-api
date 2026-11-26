using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Queries;
using Hampcoders.Electrolink.API.Profiles.Domain.Repositories;
using Hampcoders.Electrolink.API.Profiles.Domain.Services;
using Hampcoders.Electrolink.API.Profiles.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Profiles.Application.ACL;

public class ProfilesContextFacade(IProfileQueryService profileQueryService, IProfileRepository profileRepository)
    : IProfilesContextFacade
{
    public async Task<string?> GetProfileFullNameAsync(string profileId) =>
        (await profileRepository.FindByIdAsync(ProfileId.From(profileId)))?.PersonalData?.FullName;

    public async Task<string?> GetProfilePhoneAsync(string profileId) =>
        (await profileRepository.FindByIdAsync(ProfileId.From(profileId)))?.PersonalData?.PhoneNumber.Value;

    public async Task<bool> ProfileExistsAsync(string profileId) =>
        await profileRepository.FindByIdAsync(ProfileId.From(profileId)) is not null;

    public Task<(string ProfileId, string ProfileStatus)?> GetProfileClaimsAsync(string userId) =>
        profileQueryService.Handle(new GetProfileClaimsQuery(userId));
}
