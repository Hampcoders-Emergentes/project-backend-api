using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.IAM.Interfaces.REST.Resources;

public record SignUpResource(string Email, string Password, string PasswordConfirmation, string Role = "User");