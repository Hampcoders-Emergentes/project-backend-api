using Hampcoders.Electrolink.API.IAM.Infrastructure.Pipeline.Middleware.Attributes;
using Hampcoders.Electrolink.API.Shared.Infrastructure.OpenApi;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Entities;
using System.Net.Mime;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Commands;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.IAM.Domain.Services;
using Hampcoders.Electrolink.API.IAM.Interfaces.REST.Resources;
using Hampcoders.Electrolink.API.IAM.Interfaces.REST.Transform;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Mvc;
namespace Hampcoders.Electrolink.API.IAM.Interfaces.REST;

/// <summary>
///     Authentication, session refresh and password recovery. Canonical prefix: <c>/api/v1/auth</c>.
///     <see cref="LegacyAuthenticationController"/> keeps the former <c>/api/v1/authentication/*</c> routes working
///     (hidden from the OpenAPI document).
/// </summary>
[Authorize]
[ApiController]
[Route("api/v1/auth")]
[Produces(MediaTypeNames.Application.Json)]
[ApiDocTag("Available Authentication endpoints")]
public class AuthenticationController(IUserCommandService userCommandService, ILogger<AuthenticationController> logger,
    Application.Internal.OutboundServices.ITokenService tokenService) : ControllerBase
{
    /// <summary>The only 401 body of sign-in: never says whether the email exists or what failed internally.</summary>
    private static object InvalidCredentials() => ErrorBodies.Coded("Invalid email or password.", ErrorCodes.Unauthenticated);

    /// <summary>423 ACCOUNT_LOCKED with the unlock time and a Retry-After header (same contract as the worker PIN sign-in).</summary>
    private ObjectResult Locked(DateTime lockedUntilUtc, string message)
    {
        Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling((lockedUntilUtc - DateTime.UtcNow).TotalSeconds)).ToString();
        return StatusCode(StatusCodes.Status423Locked, new
        {
            message, errorCode = ErrorCodes.AccountLocked, lockedUntilUtc,
            recovery = "/api/v1/auth/forgot-password"
        });
    }

    /**
     * <summary>
     *     Sign in endpoint. It allows authenticating a user
     * </summary>
     * <param name="signInResource">The sign-in resource containing username and password.</param>
     * <returns>The authenticated user resource, including a JWT token</returns>
     */
    [HttpPost("sign-in")]
    [AllowAnonymous]
    [ApiDocOperation(
        Summary = "Sign in",
        Description = "Sign in a user",
        OperationId = "SignIn")] 
    [ApiDocResponse(StatusCodes.Status200OK, "The user was authenticated", typeof(AuthenticatedUserResource))]
    [ApiDocResponse(StatusCodes.Status401Unauthorized, "Invalid email or password (UNAUTHENTICATED)")]
    [ApiDocResponse(StatusCodes.Status423Locked, "5 consecutive failures: locked for 15 minutes (ACCOUNT_LOCKED, Retry-After)")]
    public async Task<IActionResult> SignIn([FromBody] SignInResource signInResource)
    {
        try
        {
            var signInCommand = SignInCommandFromResourceAssembler.ToCommandFromResource(signInResource);
            var authenticatedUser = await userCommandService.Handle(signInCommand);
            var resource =
                AuthenticatedUserResourceFromEntityAssembler.ToResourceFromEntity(authenticatedUser.user,
                    authenticatedUser.token, authenticatedUser.refreshToken);
            return Ok(resource);    
        }
        catch (InactiveAccountException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, ErrorBodies.AccountNotActive());
        }
        catch (AccountLockedException ex)
        {
            return Locked(ex.LockedUntilUtc, ex.Message);
        }
        catch (Exception ex) when (ex is InvalidCredentialsException or ArgumentException or UserNotFoundException)
        {
            // TS05: one body for every credential failure; the internal message is never echoed.
            return Unauthorized(InvalidCredentials());
        }
        
    }

    /**
     * <summary>
     *     Sign up endpoint. It allows creating a new user
     * </summary>
     * <param name="signUpResource">The sign-up resource containing username and password.</param>
     * <returns>A confirmation message on successful creation.</returns>
     */
    [HttpPost("sign-up")]
    [AllowAnonymous]
    [ApiDocOperation(
        Summary = "Sign-up",
        Description = "Sign up a new user",
        OperationId = "SignUp")]
    [ApiDocResponse(StatusCodes.Status201Created, "The user was created successfully", typeof(AuthenticatedUserResource))]
    [ApiDocResponse(StatusCodes.Status400BadRequest, "Invalid data or email already taken")]
    public async Task<IActionResult> SignUp([FromBody] SignUpResource signUpResource)
    {
        try {
            var signUpCommand = SignUpCommandFromResourceAssembler.ToCommandFromResource(signUpResource);
            var authenticatedUser = await userCommandService.Handle(signUpCommand);
            var resource = AuthenticatedUserResourceFromEntityAssembler.ToResourceFromEntity(authenticatedUser.user,
                authenticatedUser.token, authenticatedUser.refreshToken);
            return CreatedAtAction(nameof(SignIn), resource);
        }
        // Stays 400 (not 409) for backward compatibility; clients branch on errorCode.
        catch (EmailAlreadyInUseException) { return BadRequest(ErrorBodies.EmailAlreadyRegistered()); }
        catch (InvalidEmailException) { return BadRequest(ErrorBodies.InvalidEmail()); }
        catch (FieldValidationException ex) { return BadRequest(ErrorBodies.Field(ex)); }
        catch (ArgumentException ex) { return BadRequest(ErrorBodies.Coded(ex.Message, ErrorCodes.ValidationFailed)); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Unknown failures keep the historical 400 but never echo the internal message.
            logger.LogError(ex, "[IAM] sign-up failed");
            return BadRequest(ErrorBodies.Coded("An error occurred while creating the user.", ErrorCodes.RequestFailed));
        }
    }
    
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ApiDocOperation(
        Summary = "Refresh session",
        Description = "Exchanges a valid refresh token for a new access token and a rotated refresh token.",
        OperationId = "RefreshToken")]
    [ApiDocResponse(StatusCodes.Status200OK, "Session refreshed", typeof(AuthenticatedUserResource))]
    [ApiDocResponse(StatusCodes.Status401Unauthorized, "Invalid, expired or reused refresh token")]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenResource resource)
    {
        try
        {
            var result = await userCommandService.Handle(new RefreshTokenCommand(resource.RefreshToken));
            return Ok(AuthenticatedUserResourceFromEntityAssembler.ToResourceFromEntity(result.user, result.token, result.refreshToken));
        }
        catch (InactiveAccountException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, ErrorBodies.AccountNotActive());
        }
        catch (InvalidRefreshTokenException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
    }

    [HttpPost("refresh-claims")]
    [ApiDocOperation(
        Summary = "Refresh Claims",
        Description = "Generates a new JWT with updated profile claims. " +
                      "Call this after completing your profile.",
        OperationId = "RefreshClaims")]
    [ApiDocResponse(StatusCodes.Status200OK, "New token generated", 
        typeof(RefreshedTokenResource))]
    [ApiDocResponse(StatusCodes.Status401Unauthorized, "Invalid or expired token")]
    public async Task<IActionResult> RefreshClaims()
    {
        try
        {
            var userId = User.GetUserId();

            var command = RefreshClaimsCommandFromResourceAssembler.ToCommandFromResource(userId);
            var newToken = await userCommandService.Handle(command);
            var resource = RefreshedTokenResourceFromTokenAssembler.ToResourceFromToken(newToken);
            return Ok(resource);
        }
        catch (InactiveAccountException)
        {
            return StatusCode(StatusCodes.Status403Forbidden, ErrorBodies.AccountNotActive());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "[IAM] refresh-claims failed");
            return Unauthorized(ErrorBodies.Coded("Could not refresh claims.", ErrorCodes.Unauthenticated));
        }
    }

    /// <summary>
    ///     Ends a session (TS05). Body <c>{ "refreshToken": "..." }</c> revokes that session (no access token needed, so it
    ///     works after the access token expired). Without a refresh token, the bearer access token is required and every
    ///     session of the account is revoked ("sign out everywhere"). Always 204 once authenticated: unknown or already
    ///     revoked tokens are ignored. Access tokens stay valid until they expire; clients must drop them.
    ///     Usable by manager and worker accounts.
    /// </summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ApiDocOperation(Summary = "Log out", Description = "Revokes the given refresh token, or every refresh token of the caller.", OperationId = "Logout")]
    [ApiDocResponse(StatusCodes.Status204NoContent, "Session(s) revoked")]
    [ApiDocResponse(StatusCodes.Status401Unauthorized, "Neither a refresh token nor a valid access token was presented")]
    public async Task<IActionResult> Logout([FromBody] LogoutResource? resource)
    {
        var refreshToken = string.IsNullOrWhiteSpace(resource?.RefreshToken) ? null : resource!.RefreshToken;
        Shared.Domain.Model.ValueObjects.UserId? caller = null;
        var bearer = Request.Headers.Authorization.FirstOrDefault();
        if (bearer != null && bearer.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var userId = await tokenService.ValidateToken(bearer["Bearer ".Length..].Trim());
            if (!string.IsNullOrEmpty(userId)) caller = Shared.Domain.Model.ValueObjects.UserId.From(userId);
            else if (refreshToken == null)
                return Unauthorized(ErrorBodies.Coded("The access token is invalid or has expired.", ErrorCodes.Unauthenticated));
        }
        if (refreshToken == null && caller == null)
            return Unauthorized(ErrorBodies.Coded("A refresh token or a valid access token is required.", ErrorCodes.Unauthenticated));

        await userCommandService.Handle(new LogoutCommand(refreshToken, caller));
        return NoContent();
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [ApiDocOperation(
        Summary = "Request password reset",
        Description = "Emails a single-use reset link valid for 15 minutes. Always returns 200, whether or not the email is registered.",
        OperationId = "RequestPasswordReset")]
    [ApiDocResponse(StatusCodes.Status200OK, "If the email exists, a reset token is generated.")]
    [ApiDocResponse(StatusCodes.Status400BadRequest, "Invalid data")]
    public async Task<IActionResult> ForgotPassword([FromBody] RequestPasswordResetResource resource)
    {
        try
        {
            var command = RequestPasswordResetCommandFromResourceAssembler.ToCommandFromResource(resource);
            await userCommandService.Handle(command);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Never leak whether the account exists or whether delivery failed.
            logger.LogError(ex, "[IAM] forgot-password processing failed");
        }
        return Ok(new { message = "If the email exists, a reset link has been sent." });
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [ApiDocOperation(
        Summary = "Reset password with token",
        Description = "Resets the password using a valid reset token.",
        OperationId = "ResetPassword")]
    [ApiDocResponse(StatusCodes.Status200OK, "Password reset successfully")]
    [ApiDocResponse(StatusCodes.Status400BadRequest, "Invalid token or password policy violation")]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordResource resource)
    {
        try
        {
            var command = ResetPasswordCommandFromResourceAssembler.ToCommandFromResource(resource);
            await userCommandService.Handle(command);
            return Ok(new { message = "Password reset successfully." });
        }
        catch (FieldValidationException ex)
        {
            return BadRequest(ErrorBodies.Field(ex));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}

/// <summary>Backward-compatible alias of <see cref="AuthenticationController"/> under /api/v1/authentication. Do not use in new clients.</summary>
[Route("api/v1/authentication")]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class LegacyAuthenticationController(IUserCommandService userCommandService, ILogger<AuthenticationController> logger,
    Application.Internal.OutboundServices.ITokenService tokenService)
    : AuthenticationController(userCommandService, logger, tokenService);
