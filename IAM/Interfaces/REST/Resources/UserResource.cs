using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
namespace Hampcoders.Electrolink.API.IAM.Interfaces.REST.Resources;

public record UserResource(string Id, string Email, string Role);