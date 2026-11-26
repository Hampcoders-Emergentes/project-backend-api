using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.IAM.Domain.Model.Commands;

public record RequestPasswordResetCommand(string Email);
