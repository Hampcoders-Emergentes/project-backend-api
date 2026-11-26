using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Shared.Infrastructure;

namespace Hampcoders.Electrolink.API.Profiles.Domain.Services;

/// <summary>Command service for user profiles (store managers and kitchen workers).</summary>
public interface IProfileCommandService
{
    Task<Profile?> Handle(CreateProfileCommand command);
    Task<Profile> Handle(CompleteProfileCommand command);
    Task<Profile> Handle(UpdateProfilePersonalDataCommand command);
    Task<Profile> Handle(UploadProfilePictureCommand command);
    Task<SignedUploadData> Handle(GetProfilePhotoUploadUrlCommand command);
    Task<Profile> Handle(UpdateProfilePhotoCommand command);
    Task Handle(RemoveProfilePhotoCommand command);
    Task Handle(DeactivateProfileCommand command);
    Task Handle(ReactivateProfileCommand command);
}
