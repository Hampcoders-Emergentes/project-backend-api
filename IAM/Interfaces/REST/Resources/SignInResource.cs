using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.IAM.Interfaces.REST.Resources;

public record SignInResource(string Email, string Password);