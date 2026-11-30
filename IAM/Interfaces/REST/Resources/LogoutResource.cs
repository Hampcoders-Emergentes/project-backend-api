namespace Hampcoders.Electrolink.API.IAM.Interfaces.REST.Resources;

/// <param name="RefreshToken">Session to end. Omit it (and send the access token) to end every session of the account.</param>
public sealed record LogoutResource(string? RefreshToken);
