using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.Profiles.Domain.Model.Commands;

public record ReactivateProfileCommand(
    string ProfileId,
    string UserId);