using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.IAM.Domain.Model.Commands;

/// <summary>Ends a session (TS05).</summary>
/// <param name="RefreshToken">The session to revoke. When null, every active session of <paramref name="UserId"/> is revoked.</param>
/// <param name="UserId">The caller, when a valid access token was presented.</param>
public sealed record LogoutCommand(string? RefreshToken, UserId? UserId);
