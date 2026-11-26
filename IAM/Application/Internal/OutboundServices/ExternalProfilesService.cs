using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;

public class ExternalProfilesService(IProfilesContextFacade profilesContextFacade)
{
    public async Task<(string ProfileId, string ProfileStatus)?> GetProfileClaimsAsync(string userId) 
        => await profilesContextFacade.GetProfileClaimsAsync(userId);
}