using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;

public record GetProfilePhotoUploadUrlCommand(
    string ProfileId,
    string UserId
);
