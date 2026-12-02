using Hampcoders.Electrolink.API.Shared.Application.Auditing;
using Hampcoders.Electrolink.API.IAM.Application.Internal.OutboundServices;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Entities;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.IAM.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Exceptions;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Repositories;
using System.Security.Cryptography;

namespace Hampcoders.Electrolink.API.IAM.Application.Internal.CommandServices;

public sealed record ProvisionWorkerCommand(UserId Actor, string StoreId, string Dni, string FullName, string Pin);
public sealed record ResetWorkerPinCommand(UserId Actor, string StoreId, string WorkerId, string Pin);
public sealed record ChangeWorkerStatusCommand(UserId Actor, string StoreId, string WorkerId, bool Active);
public sealed record ListStoreWorkersQuery(UserId Actor, string StoreId);
public sealed record RenameWorkerCommand(UserId Actor, string StoreId, string WorkerId, string FullName);
public sealed record DeleteWorkerCommand(UserId Actor, string StoreId, string WorkerId);
public sealed record WorkerSignInCommand(string Dni, string Pin);

/// <param name="Status">ACTIVE or SUSPENDED.</param>
public sealed record WorkerAccountResource(string WorkerId, string Dni, string FullName, string StoreId, string Status, bool IsLocked,
    DateTime? LockedUntilUtc, DateTime ProvisionedAtUtc);

public sealed record WorkerSession(User Worker, string Token, string RefreshToken);

/// <summary>
///     Kitchen worker accounts: provisioned by the store manager, authenticated with DNI + 4-digit PIN
///     (BCrypt), locked for 15 minutes after 5 wrong PINs, and issued a store-scoped token (role WORKER, claim storeId).
/// </summary>
public sealed class WorkerAccountService(IUserRepository users, IRefreshTokenRepository refreshTokens, ITokenService tokens,
    IHashingService hashing, IUnitOfWork unitOfWork, ExternalStoreAccessService stores, ILogger<WorkerAccountService> logger,
    IAuditTrail? audit = null, WorkerCapacityGuard? capacity = null)
{
    private static string? _decoyHash;

    public async Task<WorkerAccountResource> Handle(ProvisionWorkerCommand command, CancellationToken ct)
    {
        await RequireManagedStore(command.Actor, command.StoreId, ct);
        var dni = WorkerCredential.NormalizeDni(command.Dni);
        WorkerCredential.NormalizeName(command.FullName);
        WorkerCredential.ValidatePin(command.Pin);
        if (capacity != null) await capacity.EnsureRoom(command.StoreId, ct);
        if (await users.FindWorkerByDniAsync(dni) != null || await users.ExistsByEmail(User.WorkerEmail(dni).Value))
            throw new WorkerAlreadyRegisteredException(dni);
        var worker = User.ProvisionWorker(dni, command.FullName, command.StoreId, hashing.HashPassword(command.Pin), UnusablePassword(),
            command.Actor, DateTime.UtcNow);
        await users.AddAsync(worker);
        await unitOfWork.CompleteAsync();
        logger.LogInformation("[IAM] Worker {WorkerId} provisioned for store {StoreId} by {ManagerId}", worker.Id.Value, command.StoreId, command.Actor.Value);
        Audit(AuditEventTypes.WorkerCreated, command.StoreId, worker, $"Worker account created for {worker.Worker!.FullName}");
        return Resource(worker);
    }

    public async Task<IReadOnlyList<WorkerAccountResource>> Handle(ListStoreWorkersQuery query, CancellationToken ct)
    {
        await RequireManagedStore(query.Actor, query.StoreId, ct);
        return (await users.ListWorkersAsync(query.StoreId)).Select(Resource).ToList();
    }

    public async Task<WorkerAccountResource> Handle(ResetWorkerPinCommand command, CancellationToken ct)
    {
        var worker = await RequireWorker(command.Actor, command.StoreId, command.WorkerId, ct);
        WorkerCredential.ValidatePin(command.Pin);
        worker.ResetWorkerPin(hashing.HashPassword(command.Pin));
        await unitOfWork.CompleteAsync();
        Audit(AuditEventTypes.WorkerPinReset, command.StoreId, worker, $"PIN reset for {worker.Worker!.FullName}");
        return Resource(worker);
    }

    public async Task<WorkerAccountResource> Handle(ChangeWorkerStatusCommand command, CancellationToken ct)
    {
        var worker = await RequireWorker(command.Actor, command.StoreId, command.WorkerId, ct);
        var statusBefore = worker.Status.ToString();
        if (command.Active) worker.Activate(); else worker.Suspend("Deactivated by the store manager");
        await unitOfWork.CompleteAsync();
        Audit(command.Active ? AuditEventTypes.WorkerReactivated : AuditEventTypes.WorkerDeactivated, command.StoreId, worker,
            $"Worker account of {worker.Worker!.FullName} {(command.Active ? "reactivated" : "deactivated")}",
            new AuditChangeSet().Add("status", statusBefore, worker.Status.ToString()));
        return Resource(worker);
    }

    public async Task<WorkerAccountResource> Handle(RenameWorkerCommand command, CancellationToken ct)
    {
        var worker = await RequireWorker(command.Actor, command.StoreId, command.WorkerId, ct);
        var nameBefore = worker.Worker!.FullName;
        worker.RenameWorker(command.FullName);
        await unitOfWork.CompleteAsync();
        Audit(AuditEventTypes.WorkerUpdated, command.StoreId, worker, $"Worker {nameBefore} renamed to {worker.Worker!.FullName}",
            new AuditChangeSet().Add("fullName", nameBefore, worker.Worker!.FullName));
        return Resource(worker);
    }

    /// <summary>
    ///     Deletes the worker account (its DNI can be provisioned again) and ends its sessions. Handovers, reports and roster
    ///     entries keep the worker's DNI and name as recorded.
    /// </summary>
    public async Task Handle(DeleteWorkerCommand command, CancellationToken ct)
    {
        var worker = await RequireWorker(command.Actor, command.StoreId, command.WorkerId, ct);
        var now = DateTime.UtcNow;
        foreach (var session in await refreshTokens.ListActiveByUserAsync(worker.Id, now)) session.Revoke(now);
        var name = worker.Worker?.FullName;
        users.Remove(worker);
        await unitOfWork.CompleteAsync();
        audit?.Record(new AuditEvent("WORKER_DELETED", AuditCategories.Security, $"Worker account of {name} deleted", "Worker",
            worker.Id.Value, name, null, command.StoreId));
        logger.LogInformation("[IAM] Worker {WorkerId} of store {StoreId} deleted by {ManagerId}", worker.Id.Value, command.StoreId, command.Actor.Value);
    }

    private void Audit(string eventType, string storeId, User worker, string summary, AuditChangeSet? changes = null) =>
        audit?.Record(new AuditEvent(eventType, AuditCategories.Security, summary, "Worker", worker.Id.Value, worker.Worker?.FullName,
            changes?.ToDictionaryOrNull(), storeId));

    /// <summary>Unknown DNI and wrong PIN are indistinguishable (same error, comparable timing).</summary>
    public async Task<WorkerSession> Handle(WorkerSignInCommand command)
    {
        var now = DateTime.UtcNow;
        var dni = (command.Dni ?? "").Trim();
        var pin = command.Pin ?? "";
        var worker = dni.Length == 8 ? await users.FindWorkerByDniAsync(dni) : null;
        if (worker?.Worker == null)
        {
            hashing.VerifyPassword(pin, DecoyHash());
            logger.LogWarning("[IAM] Worker sign-in failed: unknown DNI");
            throw new InvalidCredentialsException("Invalid DNI or PIN");
        }

        bool accepted;
        try
        {
            accepted = worker.CompletePinSignIn(pin.Length == 4 && hashing.VerifyPassword(pin, worker.Worker.PinHash), now);
        }
        catch (WorkerAccountLockedException)
        {
            await unitOfWork.CompleteAsync();
            logger.LogWarning("[IAM] Worker {WorkerId} is locked after repeated wrong PINs", worker.Id.Value);
            throw;
        }
        if (!accepted)
        {
            await unitOfWork.CompleteAsync();
            logger.LogWarning("[IAM] Worker {WorkerId} sign-in failed: wrong PIN ({Attempts} consecutive)", worker.Id.Value, worker.Worker.FailedPinAttempts);
            throw new InvalidCredentialsException("Invalid DNI or PIN");
        }
        // Checked after the PIN, so the account status is only revealed with valid credentials.
        if (worker.Status != EUserStatus.Active) throw new InactiveAccountException();

        var token = tokens.GenerateToken(worker);
        var raw = tokens.GenerateRefreshTokenValue();
        await refreshTokens.AddAsync(RefreshToken.Issue(worker.Id, tokens.HashRefreshToken(raw), tokens.RefreshTokenLifetime, now));
        await unitOfWork.CompleteAsync();
        logger.LogInformation("[IAM] Worker {WorkerId} signed in with PIN for store {StoreId}", worker.Id.Value, worker.Worker.StoreId);
        return new(worker, token, raw);
    }

    private async Task RequireManagedStore(UserId actor, string storeId, CancellationToken ct)
    {
        if (!await stores.CanManage(actor, storeId, ct)) throw new HierarchyNotFoundException();
    }

    private async Task<User> RequireWorker(UserId actor, string storeId, string workerId, CancellationToken ct)
    {
        await RequireManagedStore(actor, storeId, ct);
        if (string.IsNullOrWhiteSpace(workerId) || workerId.Length > 64) throw new WorkerNotFoundException();
        var worker = await users.FindByIdAsync(UserId.From(workerId));
        return worker?.Worker?.StoreId == storeId ? worker : throw new WorkerNotFoundException();
    }

    private HashedPassword UnusablePassword() => HashedPassword.FromHash(hashing.HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));

    private string DecoyHash() => _decoyHash ??= hashing.HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)));

    public static WorkerAccountResource Resource(User u) => new(u.Id.Value, u.Worker!.Dni, u.Worker.FullName, u.Worker.StoreId,
        u.Status == EUserStatus.Active ? "ACTIVE" : "SUSPENDED", u.Worker.IsLocked(DateTime.UtcNow), u.Worker.LockedUntilUtc, u.Worker.ProvisionedAtUtc);
}
