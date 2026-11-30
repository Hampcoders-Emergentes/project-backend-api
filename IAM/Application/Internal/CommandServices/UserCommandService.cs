using Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
﻿using Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Commands;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Entities;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IAM.Domain.Repositories;
using Hampcoders.Electrolink.API.IAM.Domain.Services;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using MediatR;

namespace Hampcoders.Electrolink.API.IAM.Application.Internal.CommandServices;

/**
 * <summary>
 *     The user command service
 * </summary>
 * <remarks>
 *     This class is used to handle user commands
 * </remarks>
 */
public class UserCommandService(
    IUserRepository userRepository,
    IRefreshTokenRepository refreshTokenRepository,
    ITokenService tokenService,
    IHashingService hashingService,
    IUnitOfWork unitOfWork,

    ILogger<UserCommandService> logger,
    ExternalProfilesService externalProfilesService)
    : IUserCommandService
{
    /**
     * <summary>
     *     Handle sign in command
     * </summary>
     * <param name="command">The sign in command</param>
     * <returns>The authenticated user and the JWT token</returns>
     */
    public async Task<(User user, string token, string refreshToken)> Handle(SignInCommand command)
    {
        var user = await userRepository.FindByEmailAsync(command.Email) ?? throw new InvalidCredentialsException("Invalid username or password");
        // Workers authenticate only with DNI + PIN (POST /api/v1/auth/worker/sign-in).
        if (user.Worker != null) throw new InvalidCredentialsException("Invalid username or password");

        var now = DateTime.UtcNow;
        bool accepted;
        try
        {
            // US37 S3: a locked account is refused before the password is even checked.
            accepted = user.CompletePasswordSignIn(
                !user.IsSignInLocked(now) && hashingService.VerifyPassword(command.Password, user.PasswordHash.Value), now);
        }
        catch (AccountLockedException)
        {
            await unitOfWork.CompleteAsync();
            logger.LogWarning("[IAM BC] Sign-in refused for user {UserId}: account locked after repeated failures.", user.Id.Value);
            throw;
        }
        if (!accepted)
        {
            await unitOfWork.CompleteAsync();
            logger.LogWarning("[IAM BC] Failed sign-in for user {UserId}: invalid password ({Attempts} consecutive).",
                user.Id.Value, user.FailedSignInAttempts);
            throw new InvalidCredentialsException("Invalid username or password");
        }
        // Checked after the password, so the account status is only revealed with valid credentials (M3.28).
        if (user.Status != EUserStatus.Active) throw new InactiveAccountException();
        var profileClaims = await externalProfilesService.GetProfileClaimsAsync(user.Id.Value);

        var token = tokenService.GenerateToken(user, profileClaims);
        var refreshToken = await IssueRefreshTokenAsync(user.Id);
        await unitOfWork.CompleteAsync();

        user.RecordSignIn();


        logger.LogInformation("[IAM BC] Usuario {Email} inició sesión exitosamente.", command.Email);
        return (user, token, refreshToken);
    }

    /**
     * <summary>
     *     Handle sign-up command
     * </summary>
     * <param name="command">The sign-up command</param>
     * <returns>A confirmation message on successful creation.</returns>
     */
    public async Task<(User user, string token, string refreshToken)> Handle(SignUpCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Email) || string.IsNullOrWhiteSpace(command.Password) || string.IsNullOrWhiteSpace(command.PasswordConfirmation))
            throw new ArgumentException("Username and passwords cannot be empty");

        EnsurePasswordLength(command.Password, "password");

        if (command.Password != command.PasswordConfirmation)
            throw new PasswordRejectedException("passwordConfirmation", ErrorCodes.PasswordsDoNotMatch, "Password and confirmation do not match.");
        
        if (await userRepository.ExistsByEmail(command.Email))
            throw new EmailAlreadyInUseException(Email.From(command.Email));
        
        var hash = HashedPassword.FromHash(hashingService.HashPassword(command.Password));
        var role = Enum.TryParse<AccessRole>(command.Role, ignoreCase: true, out var parsedRole)
            ? parsedRole
            : AccessRole.Manager;

        // Workers are provisioned by their store manager; admins are seeded. Self-registration is for managers only.
        if (role != AccessRole.Manager)
            throw new FieldValidationException("role", ErrorCodes.RoleNotAllowed, "Public registration only allows the Manager role.");

        var user = User.Create(Email.From(command.Email), hash, role);
        
        await userRepository.AddAsync(user);
        await unitOfWork.CompleteAsync();
        
        
        var profileClaims = await externalProfilesService.GetProfileClaimsAsync(user.Id.Value);
        var token = tokenService.GenerateToken(user, profileClaims);
        var refreshToken = await IssueRefreshTokenAsync(user.Id);
        await unitOfWork.CompleteAsync();

        return (user, token, refreshToken);
    }

    /// <summary>
    ///     Rotates a refresh token. Presenting an already-revoked token signals theft/replay,
    ///     so every active session of that user is revoked.
    /// </summary>
    public async Task<(User user, string token, string refreshToken)> Handle(RefreshTokenCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.RefreshToken)) throw new InvalidRefreshTokenException();

        var now = DateTime.UtcNow;
        var presentedHash = tokenService.HashRefreshToken(command.RefreshToken);
        var stored = await refreshTokenRepository.FindByHashAsync(presentedHash) ?? throw new InvalidRefreshTokenException();

        // A token ended by logout or a password change is simply dead; only a token that was already rotated (replaced by
        // a newer one) signals theft/replay.
        if (stored.IsRevoked && stored.ReplacedByTokenHash == null) throw new InvalidRefreshTokenException("Refresh token revoked");

        if (stored.IsRevoked)
        {
            foreach (var active in await refreshTokenRepository.ListActiveByUserAsync(stored.UserId, now))
                active.Revoke(now);
            await unitOfWork.CompleteAsync();
            logger.LogWarning("[IAM] Revoked refresh token reuse detected for user {UserId}; all sessions revoked.", stored.UserId.Value);
            throw new InvalidRefreshTokenException("Refresh token reuse detected");
        }

        if (stored.IsExpired(now)) throw new InvalidRefreshTokenException("Refresh token expired");

        var user = await userRepository.FindByIdAsync(stored.UserId) ?? throw new InvalidRefreshTokenException();
        if (user.Status != EUserStatus.Active) throw new InactiveAccountException();

        var newRaw = tokenService.GenerateRefreshTokenValue();
        var newHash = tokenService.HashRefreshToken(newRaw);
        stored.Revoke(now, newHash);
        await refreshTokenRepository.AddAsync(RefreshToken.Issue(user.Id, newHash, tokenService.RefreshTokenLifetime, now));

        var profileClaims = await externalProfilesService.GetProfileClaimsAsync(user.Id.Value);
        var accessToken = tokenService.GenerateToken(user, profileClaims);
        await unitOfWork.CompleteAsync();
        return (user, accessToken, newRaw);
    }

    /// <summary>
    ///     TS05 logout. With a refresh token, that session is revoked (possession of the token is the credential, so an
    ///     expired access token is not needed). Without one, every active session of <see cref="LogoutCommand.UserId"/> is
    ///     revoked. Unknown or already-revoked tokens are ignored: logout is idempotent and reveals nothing.
    /// </summary>
    /// <returns>Number of sessions revoked.</returns>
    public async Task<int> Handle(LogoutCommand command)
    {
        var now = DateTime.UtcNow;
        var revoked = 0;
        if (!string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            if (command.RefreshToken.Length > 512) return 0;
            var stored = await refreshTokenRepository.FindByHashAsync(tokenService.HashRefreshToken(command.RefreshToken));
            // A token of another account presented with a bearer token is ignored rather than revoked.
            if (stored != null && stored.IsActive(now) && (command.UserId == null || stored.UserId == command.UserId))
            {
                stored.Revoke(now);
                revoked = 1;
            }
        }
        else if (command.UserId != null)
        {
            revoked = await RevokeAllSessionsAsync(command.UserId, now);
        }
        else
        {
            throw new InvalidRefreshTokenException("A refresh token or an access token is required.");
        }
        await unitOfWork.CompleteAsync();
        logger.LogInformation("[IAM] Logout: {Count} session(s) revoked", revoked);
        return revoked;
    }

    private async Task<int> RevokeAllSessionsAsync(UserId userId, DateTime nowUtc)
    {
        var active = await refreshTokenRepository.ListActiveByUserAsync(userId, nowUtc);
        foreach (var session in active) session.Revoke(nowUtc);
        return active.Count;
    }

    private async Task<string> IssueRefreshTokenAsync(UserId userId)
    {
        var raw = tokenService.GenerateRefreshTokenValue();
        await refreshTokenRepository.AddAsync(
            RefreshToken.Issue(userId, tokenService.HashRefreshToken(raw), tokenService.RefreshTokenLifetime, DateTime.UtcNow));
        return raw;
    }

    public async Task<bool> Handle(UpdatePasswordCommand command)
    {
        // Same policy as sign-up and reset-password; checked before any lookup or hashing.
        EnsurePasswordLength(command.NewPassword, "newPassword");

        var user = await userRepository.FindByIdAsync(UserId.From(command.UserId));
        if (user == null) throw new ArgumentException("User not found.");

        if (!hashingService.VerifyPassword(command.CurrentPassword, user.PasswordHash.Value))
        {
            logger.LogWarning("Invalid current password for user {UserId}", command.UserId);
            throw new InvalidCredentialsException("Current password is incorrect.");
        }

        var newHash = HashedPassword.FromHash(hashingService.HashPassword(command.NewPassword));
        user.UpdatePasswordHash(newHash);
        // TS05: a password change ends every session (refresh token) of the account, including the caller's.
        await RevokeAllSessionsAsync(user.Id, DateTime.UtcNow);
        await unitOfWork.CompleteAsync();


        logger.LogInformation("[IAM BC] Contraseña del usuario {UserId} actualizada.", command.UserId);
        return true;
    }

    public async Task<string> Handle(RefreshClaimsCommand command)
    {
        var user = await userRepository.FindByIdAsync(command.UserId) ?? throw new UserNotFoundException("User not found");
        if (user.Status != EUserStatus.Active) throw new InactiveAccountException();

        var profileClaims = await externalProfilesService.GetProfileClaimsAsync(user.Id.Value);
        return tokenService.GenerateToken(user, profileClaims);
    }

    public async Task Handle(SuspendUserAccountCommand command)
    {
        var user = await userRepository.FindByIdAsync(UserId.From(command.UserId))
            ?? throw new ArgumentException($"User {command.UserId} not found.");

        user.Suspend(command.Reason);
        userRepository.Update(user);
        await unitOfWork.CompleteAsync();


        logger.LogInformation("[IAM] User {UserId} suspended: {Reason}", command.UserId, command.Reason);
    }

    public async Task Handle(ActivateUserAccountCommand command)
    {
        var user = await userRepository.FindByIdAsync(UserId.From(command.UserId))
            ?? throw new ArgumentException($"User {command.UserId} not found.");

        user.Activate();
        userRepository.Update(user);
        await unitOfWork.CompleteAsync();


        logger.LogInformation("[IAM] User {UserId} activated", command.UserId);
    }

    public async Task Handle(RequestPasswordResetCommand command)
    {
        // Anti-enumeration: an unknown email is indistinguishable from a known one for the caller.
        var user = await userRepository.FindByEmailAsync(command.Email);
        if (user is null)
        {
            logger.LogInformation("[IAM] Password reset requested for an unregistered email; ignoring.");
            return;
        }

        user.RequestPasswordReset();
        userRepository.Update(user);
        await unitOfWork.CompleteAsync();


        logger.LogInformation("[IAM] Password reset requested for {Email}", command.Email);
    }

    public const int MinPasswordLength = 8;
    public const int MaxPasswordLength = 128;

    /// <summary>One password policy for sign-up, change-password and reset-password: 8–128 characters.</summary>
    private static void EnsurePasswordLength(string? password, string field)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength || password.Length > MaxPasswordLength)
            throw new PasswordRejectedException(field, ErrorCodes.PasswordLength,
                $"Password must contain between {MinPasswordLength} and {MaxPasswordLength} characters.");
    }

    public async Task Handle(ResetPasswordCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.ResetToken) || command.ResetToken.Length > 200)
            throw new ArgumentException("Invalid or expired reset token.");
        EnsurePasswordLength(command.NewPassword, "newPassword");
        if (command.NewPassword != command.NewPasswordConfirmation)
            throw new PasswordRejectedException("newPasswordConfirmation", ErrorCodes.PasswordsDoNotMatch, "Passwords do not match.");

        var user = await userRepository.FindByPasswordResetTokenAsync(PasswordResetToken.HashOf(command.ResetToken))
            ?? throw new ArgumentException("Invalid or expired reset token.");

        var newHash = hashingService.HashPassword(command.NewPassword);
        user.ResetPassword(command.ResetToken, newHash);
        userRepository.Update(user);
        // A password reset ends every existing session.
        await RevokeAllSessionsAsync(user.Id, DateTime.UtcNow);
        await unitOfWork.CompleteAsync();


        logger.LogInformation("[IAM] Password reset completed for user {UserId}", user.Id.Value);
    }
}