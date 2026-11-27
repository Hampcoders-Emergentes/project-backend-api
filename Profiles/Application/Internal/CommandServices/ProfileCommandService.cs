using Hampcoders.Electrolink.API.Profiles.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Profiles.Domain.Repositories;
using Hampcoders.Electrolink.API.Profiles.Domain.Services;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Entities;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Infrastructure;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Interfaces;
using MediatR;

namespace Hampcoders.Electrolink.API.Profiles.Application.Internal.CommandServices;

public class ProfileCommandService(
  IProfileRepository profileRepository,
  IFileStorageService fileStorageService,
  IOrphanedFileRepository orphanedFileRepository,
  ExternalIamService externalIamService,
  IUnitOfWork unitOfWork,

  IProfileUniquenessChecker uniquenessChecker,
  ILogger<ProfileCommandService> logger)
  : IProfileCommandService
{

  public async Task<Profile?> Handle(CreateProfileCommand command)
  { 
      var userId = UserId.From(command.UserId);
      
      if (await profileRepository.ExistsByUserIdAsync(userId))
      {
          logger.LogWarning("[Profiles BC] Perfil ya existe para {UserId}. Evento duplicado ignorado.", command.UserId);
          return await profileRepository.FindByUserIdAsync(userId);
      }
      
      var profile = Profile.Create(userId);
      await profileRepository.AddAsync(profile);
      await unitOfWork.CompleteAsync();
      
      return profile;
  }

  public async Task<Profile> Handle(CompleteProfileCommand command)
  {
      var profile = await profileRepository.FindByUserIdAsync(UserId.From(command.UserId))
          ?? throw new ArgumentException("Profile not found.");

      var personalData = PersonalData.Create(
          command.FirstName,
          command.LastName,
          PhoneNumber.From(command.PhoneNumber),
          Dni.From(command.Dni),
          DateOfBirth.From(command.DateOfBirth),
          Address.Create(command.Street, command.Number, command.District, command.City, command.Country, command.PostalCode));

      await profile.Complete(personalData, uniquenessChecker);

      profileRepository.Update(profile);
      await unitOfWork.CompleteAsync();
      return profile;
  }

  public async Task<Profile> Handle(UpdateProfilePersonalDataCommand command)
  {
      var profile = await profileRepository.FindByIdAsync(
          ProfileId.From(command.ProfileId)) ?? throw new ArgumentException("Profile not found.");
      
      EnsureOwnership(profile, command.UserId);

      // Validate everything before touching the aggregate, so a rejected request changes nothing (400, no commit).
      // Omitted (null) fields keep their value; a field that is sent must not be blank.
      EnsureNotBlank(command.FirstName, "firstName");
      EnsureNotBlank(command.LastName, "lastName");
      EnsureNotBlank(command.PhoneNumber, "phoneNumber");
      EnsureNotBlank(command.Street, "street");
      EnsureNotBlank(command.Number, "number");
      EnsureNotBlank(command.District, "district");
      EnsureNotBlank(command.City, "city");
      EnsureNotBlank(command.Country, "country");
      EnsureNotBlank(command.PostalCode, "postalCode");

      var phone = command.PhoneNumber is not null
          ? PhoneNumber.From(command.PhoneNumber.Trim())
          : null;

      Address? address = null;
      if (command.Street is not null || command.Number is not null || command.District is not null ||
          command.City is not null || command.Country is not null || command.PostalCode is not null)
      {
          // An Incomplete profile has no personal data; UpdatePersonalData rejects it with 409 below.
          address = profile.PersonalData?.Address.Update(
              command.Street, command.Number, command.District, command.City, command.Country, command.PostalCode);
      }

      profile.UpdatePersonalData(command.FirstName, command.LastName, phone, address);

      profileRepository.Update(profile);
      await unitOfWork.CompleteAsync();
      return profile;
  }

  public async Task<Profile> Handle(UploadProfilePictureCommand command)
  {
      var profile = await profileRepository.FindByIdAsync(ProfileId.From(command.ProfileId)) 
          ?? throw new ArgumentException("Profile not found.");

      EnsureOwnership(profile, command.UserId);

      using var stream = command.FileStream;
      var fileName = command.FileName;
      
      var result = await fileStorageService.UploadProfilePhotoAsync(profile.UserId.Value, stream, fileName);
      
      var photo = ProfilePhoto.Create(result.PublicUrl, result.ProviderId);
      profile.UpdateProfilePhoto(photo);

      profileRepository.Update(profile);
      await unitOfWork.CompleteAsync();

      return profile;
  }

  public async Task<SignedUploadData> Handle(GetProfilePhotoUploadUrlCommand command)
  {
      var profile = await profileRepository.FindByIdAsync(
          ProfileId.From(command.ProfileId)) ?? throw new ArgumentException("Profile not found.");

      EnsureOwnership(profile, command.UserId);

      return await fileStorageService.GetSignedUploadUrlForProfileAsync(profile.UserId.Value);
  }

  public async Task<Profile> Handle(UpdateProfilePhotoCommand command)
  {
      var profile = await profileRepository.FindByIdAsync(
          ProfileId.From(command.ProfileId)) ?? throw new ArgumentException("Profile not found.");

      EnsureOwnership(profile, command.UserId);

      try
      {
          if (profile.Photo is not null)
          {
              await fileStorageService.DeleteProfilePhotoAsync(profile.UserId.Value, profile.Photo.ProviderId);
          }

          var photo = ProfilePhoto.Create(command.PublicUrl, command.ProviderId);
          profile.UpdateProfilePhoto(photo);

          profileRepository.Update(profile);
          await unitOfWork.CompleteAsync();

          return profile;
      }
      catch
      {
          await orphanedFileRepository.AddAsync(
              OrphanedFileDeletion.Create(command.ProviderId, $"electrolink/profiles/{profile.UserId.Value}/avatar", "Profile photo registration failed"));
          await unitOfWork.CompleteAsync();
          throw;
      }
  }

  public async Task Handle(RemoveProfilePhotoCommand command)
  {
      var profile = await profileRepository.FindByIdAsync(
          ProfileId.From(command.ProfileId)) ?? throw new ArgumentException("Profile not found.");

      EnsureOwnership(profile, command.UserId);

      var oldProviderId = profile.RemoveProfilePhoto();

      if (oldProviderId is not null)
      {
          try
          {
              await fileStorageService.DeleteProfilePhotoAsync(profile.UserId.Value, oldProviderId);
          }
          catch
          {
              await orphanedFileRepository.AddAsync(
                  OrphanedFileDeletion.Create(oldProviderId, $"electrolink/profiles/{profile.UserId.Value}/avatar", "Profile photo deletion failed"));
          }
      }

      profileRepository.Update(profile);
      await unitOfWork.CompleteAsync();
  }

  public async Task Handle(DeactivateProfileCommand command)
  {
      var profile = await profileRepository.FindByIdAsync(
          ProfileId.From(command.ProfileId)) ?? throw new ArgumentException("Profile not found.");
      
      EnsureOwnership(profile, command.UserId);
      
      profile.Deactivate();
      profileRepository.Update(profile);
      await unitOfWork.CompleteAsync();
  }

  public async Task Handle(ReactivateProfileCommand command)
  {
      var profile = await profileRepository.FindByIdAsync(
          ProfileId.From(command.ProfileId)) ?? throw new ArgumentException("Profile not found.");

      EnsureOwnership(profile, command.UserId);

      profile.Reactivate();

      profileRepository.Update(profile);
      await unitOfWork.CompleteAsync();
  }
  
  
  private static void EnsureNotBlank(string? value, string field)
  {
      if (value is not null && string.IsNullOrWhiteSpace(value))
          throw new ArgumentException($"{field} cannot be blank.");
  }

  private static void EnsureOwnership(Profile profile, string userId)
  {
      if (profile.UserId != UserId.From(userId))
          throw new UnauthorizedProfileAccessException();
  }
}
