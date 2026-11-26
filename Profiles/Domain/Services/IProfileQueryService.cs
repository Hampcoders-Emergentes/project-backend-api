using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Queries;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ReadModels;

namespace Hampcoders.Electrolink.API.Profiles.Domain.Services;

/// <summary>Query service for user profiles.</summary>
public interface IProfileQueryService
{
    Task<Profile?> Handle(GetProfileByIdQuery query);
    Task<Profile?> Handle(GetProfileInfoByUserIdQuery query);
    Task<Profile?> Handle(GetMyProfileQuery query);
    Task<ProfileStatusReadModel?> Handle(GetProfileStatusQuery query);
    Task<(string ProfileId, string ProfileStatus)?> Handle(GetProfileClaimsQuery query);
}
