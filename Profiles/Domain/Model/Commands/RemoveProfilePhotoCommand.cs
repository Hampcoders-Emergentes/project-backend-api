using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;

public record RemoveProfilePhotoCommand(
    string ProfileId,
    string UserId
);
