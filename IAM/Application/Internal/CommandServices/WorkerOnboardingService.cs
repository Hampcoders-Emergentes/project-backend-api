using System.Security.Cryptography;
using Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Entities;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IAM.Domain.Repositories;
using Hampcoders.Electrolink.API.Notifications.Interfaces.ACL;
using Hampcoders.Electrolink.API.Shared.Application.Auditing;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using Hampcoders.Electrolink.API.Subscriptions.Interfaces.ACL;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.IAM.Application.Internal.CommandServices;

public sealed record GetStoreWorkerInviteQuery(UserId Actor, string StoreId);
public sealed record RotateStoreWorkerInviteCommand(UserId Actor, string StoreId);
public sealed record JoinStoreAsWorkerCommand(string? InviteCode, string? FullName, string? Email, string? Dni, string? Pin, string? RoleLabel);

public sealed record StoreWorkerInviteResource(string StoreId, string StoreName, string InviteCode, string QrPayload, DateTime ExpiresAtUtc, bool IsActive);
public sealed record WorkerInvitePreviewResource(bool Valid, string StoreId, string StoreName, DateTime ExpiresAtUtc);
public sealed record WorkerJoinSession(User Worker, string StoreName, string Token, string RefreshToken, TimeSpan ExpiresIn);

/// <summary>The code is unknown (<see cref="Known"/> false) or was rotated or has expired (true).</summary>
public sealed class InviteInvalidOrExpiredException(bool known) : Exception("The invite is invalid or has expired."), ICodedError
{
    public bool Known { get; } = known;
    public string ErrorCode => ErrorCodes.InviteInvalidOrExpired;
}

/// <summary>The DNI is already registered as a worker (QR self-registration).</summary>
public sealed class WorkerAlreadyExistsException(string dni) : Exception($"A worker account already exists for DNI {dni}."), ICodedError
{
    public string ErrorCode => ErrorCodes.WorkerAlreadyExists;
}

/// <summary>
///     QR onboarding of kitchen workers. The manager shows the store's invite (code + QR); a new worker previews it and
///     registers (name, email, DNI, PIN) and gets a signed-in worker session at once, without the manager provisioning them.
/// </summary>
public sealed class WorkerOnboardingService(IStoreWorkerInviteRepository invites, IUserRepository users, IRefreshTokenRepository refreshTokens,
    ITokenService tokens, IHashingService hashing, IUnitOfWork unitOfWork, ExternalStoreAccessService stores,
    ExternalSubscriptionPlanService plans, IStoreRealtimeChannel realtime, IConfiguration configuration,
    ILogger<WorkerOnboardingService> logger, IAuditTrail? audit = null)
{
    public const string WorkerJoinedEvent = "WorkerJoined";
    public const int MaxRoleLabelLength = 60;

    /// <summary>The store's open invite; a new one is issued when there is none or it has expired.</summary>
    public async Task<StoreWorkerInviteResource> Handle(GetStoreWorkerInviteQuery query, CancellationToken ct)
    {
        var storeName = await RequireManagedStore(query.Actor, query.StoreId, ct);
        var now = DateTime.UtcNow;
        var active = await invites.FindActiveAsync(query.StoreId, now, ct);
        if (active == null)
        {
            // Expired invites stay on record until replaced: close them so a store never has stale open ones.
            active = await Replace(query.Actor, query.StoreId, now, ct);
            await unitOfWork.CompleteAsync();
        }
        return Resource(active, storeName);
    }

    /// <summary>Revokes the open invite(s) and issues a fresh code: anyone holding the old QR is refused from now on.</summary>
    public async Task<StoreWorkerInviteResource> Handle(RotateStoreWorkerInviteCommand command, CancellationToken ct)
    {
        var storeName = await RequireManagedStore(command.Actor, command.StoreId, ct);
        var invite = await Replace(command.Actor, command.StoreId, DateTime.UtcNow, ct);
        await unitOfWork.CompleteAsync();
        logger.LogInformation("[IAM] Worker invite of store {StoreId} rotated by {ManagerId}", command.StoreId, command.Actor.Value);
        audit?.Record(new AuditEvent(AuditEventTypes.WorkerInviteRotated, AuditCategories.Security,
            $"Worker invite code of {storeName} rotated; the previous code no longer works", "Store", command.StoreId, storeName, null, command.StoreId));
        return Resource(invite, storeName);
    }

    /// <summary>Public: what the mobile app shows before asking the worker for their data.</summary>
    /// <exception cref="InviteInvalidOrExpiredException"/>
    public async Task<WorkerInvitePreviewResource> Preview(string? inviteCode, CancellationToken ct)
    {
        var (invite, storeName) = await ResolveInvite(inviteCode, DateTime.UtcNow, ct);
        return new(true, invite.StoreId, storeName, invite.ExpiresAtUtc);
    }

    /// <exception cref="InviteInvalidOrExpiredException"/>
    /// <exception cref="FieldValidationException">A field is missing or malformed.</exception>
    /// <exception cref="PlanLimitExceededException">The store's plan allows no more workers.</exception>
    /// <exception cref="WorkerAlreadyExistsException"/>
    /// <exception cref="EmailAlreadyInUseException"/>
    public async Task<WorkerJoinSession> Handle(JoinStoreAsWorkerCommand command, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var (invite, storeName) = await ResolveInvite(command.InviteCode, now, ct);
        var fullName = ParseFullName(command.FullName);
        var email = ParseEmail(command.Email);
        var dni = Validated("dni", command.Dni, () => WorkerCredential.NormalizeDni(command.Dni));
        var pin = Validated("pin", command.Pin, () => { WorkerCredential.ValidatePin(command.Pin); return command.Pin!; });
        var roleLabel = RoleLabel(command.RoleLabel);

        if (await stores.OwnerOf(invite.StoreId, ct) is { } owner)
        {
            var limits = await plans.LimitsFor(owner, ct);
            PlanLimitGuard.EnsureRoom(limits, limits.MaxWorkersPerStore, await users.CountWorkersAsync(invite.StoreId), "workers");
        }
        if (await users.FindWorkerByDniAsync(dni) != null) throw new WorkerAlreadyExistsException(dni);
        if (await users.ExistsByEmail(email.Value)) throw new EmailAlreadyInUseException(email);

        var worker = User.ProvisionWorker(dni, fullName, invite.StoreId, hashing.HashPassword(pin), UnusablePassword(),
            UserId.From(invite.CreatedByUserId), now, email, roleLabel);
        await users.AddAsync(worker);
        // The same transaction opens the session, so a worker is never created without being able to use the account.
        var token = tokens.GenerateToken(worker);
        var rawRefresh = tokens.GenerateRefreshTokenValue();
        await refreshTokens.AddAsync(RefreshToken.Issue(worker.Id, tokens.HashRefreshToken(rawRefresh), tokens.RefreshTokenLifetime, now));
        try { await unitOfWork.CompleteAsync(); }
        catch (DbUpdateException)
        {
            // Two registrations raced past the checks above; the unique indexes decided.
            if (await users.ExistsByEmail(email.Value)) throw new EmailAlreadyInUseException(email);
            throw new WorkerAlreadyExistsException(dni);
        }
        logger.LogInformation("[IAM] Worker {WorkerId} joined store {StoreId} through invite {InviteId}", worker.Id.Value, invite.StoreId, invite.Id);

        audit?.Record(new AuditEvent(AuditEventTypes.WorkerJoinedViaQr, AuditCategories.Operations,
            $"{fullName} joined {storeName} through the QR invite", "Worker", worker.Id.Value, fullName, null, invite.StoreId));
        await Announce(invite.StoreId, worker, now, ct);
        return new(worker, storeName, token, rawRefresh, tokens.AccessTokenLifetime);
    }

    private async Task Announce(string storeId, User worker, DateTime now, CancellationToken ct)
    {
        try
        {
            await realtime.PublishAsync(storeId, WorkerJoinedEvent,
                new { storeId, workerId = worker.Id.Value, fullName = worker.Worker!.FullName, roleLabel = worker.Worker.RoleLabel, joinedAtUtc = now }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The account exists and the session was issued: a missed live notification must not fail the join.
            logger.LogWarning(ex, "[IAM] Could not announce worker {WorkerId} joining store {StoreId}", worker.Id.Value, storeId);
        }
    }

    private async Task<(StoreWorkerInvite Invite, string StoreName)> ResolveInvite(string? rawCode, DateTime now, CancellationToken ct)
    {
        var code = StoreWorkerInvite.NormalizeCode(rawCode);
        var invite = code == null ? null : await invites.FindByCodeAsync(code, ct);
        if (invite == null) throw new InviteInvalidOrExpiredException(known: false);
        if (!invite.IsActive(now)) throw new InviteInvalidOrExpiredException(known: true);
        // The store may have been deleted after the invite was issued.
        var storeName = await stores.StoreName(invite.StoreId, ct) ?? throw new InviteInvalidOrExpiredException(known: true);
        return (invite, storeName);
    }

    private async Task<StoreWorkerInvite> Replace(UserId actor, string storeId, DateTime now, CancellationToken ct)
    {
        foreach (var open in await invites.ListUnrevokedAsync(storeId, ct)) open.Revoke(now);
        var days = Math.Clamp(configuration.GetValue("WorkerInvites:LifetimeDays", 7), 1, 90);
        var invite = StoreWorkerInvite.Issue(storeId, actor.Value, now, TimeSpan.FromDays(days));
        await invites.AddAsync(invite);
        return invite;
    }

    private async Task<string> RequireManagedStore(UserId actor, string storeId, CancellationToken ct)
    {
        if (!await stores.CanManage(actor, storeId, ct)) throw new HierarchyNotFoundException();
        return await stores.StoreName(storeId, ct) ?? throw new HierarchyNotFoundException();
    }

    private static StoreWorkerInviteResource Resource(StoreWorkerInvite i, string storeName) =>
        new(i.StoreId, storeName, i.Code, i.QrPayload, i.ExpiresAtUtc, i.IsActive(DateTime.UtcNow));

    private static Email ParseEmail(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) throw new FieldValidationException("email", ErrorCodes.FieldRequired, "email is required.");
        try { return Email.From(raw); }
        catch (InvalidEmailException) { throw new FieldValidationException("email", ErrorCodes.FieldInvalidEmail, "The email address is not valid."); }
    }

    private static string? RoleLabel(string? raw)
    {
        var value = (raw ?? "").Trim();
        if (value.Length == 0) return null;
        if (value.Length > MaxRoleLabelLength)
            throw new FieldValidationException("roleLabel", ErrorCodes.FieldTooLong, $"roleLabel must contain at most {MaxRoleLabelLength} characters.");
        return value;
    }

    private static string ParseFullName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) throw new FieldValidationException("fullName", ErrorCodes.FieldRequired, "fullName is required.");
        var length = raw.Trim().Length;
        if (length < 2) throw new FieldValidationException("fullName", ErrorCodes.FieldTooShort, "fullName must contain between 2 and 120 characters.");
        if (length > 120) throw new FieldValidationException("fullName", ErrorCodes.FieldTooLong, "fullName must contain between 2 and 120 characters.");
        return WorkerCredential.NormalizeName(raw);
    }

    /// <summary>Required check plus a domain validation whose failure is reported against <paramref name="field"/>.</summary>
    private static string Validated(string field, string? raw, Func<string> validate)
    {
        if (string.IsNullOrWhiteSpace(raw)) throw new FieldValidationException(field, ErrorCodes.FieldRequired, $"{field} is required.");
        try { return validate(); }
        catch (ArgumentException ex) when (ex is not FieldValidationException)
        {
            throw new FieldValidationException(field, ErrorCodes.FieldInvalidFormat, ex.Message);
        }
    }

    private HashedPassword UnusablePassword() => HashedPassword.FromHash(hashing.HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));
}
