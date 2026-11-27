namespace Hampcoders.Electrolink.API.IAM.Domain.Model.Exceptions;

/// <summary>US35 S3: an active worker account already uses this DNI; the existing account is kept.</summary>
public sealed class WorkerAlreadyRegisteredException(string dni)
    : Exception($"A worker account already exists for DNI {dni}. The existing account was kept.");

/// <summary>Too many wrong PINs: the credential is locked until <see cref="LockedUntilUtc"/>.</summary>
public sealed class WorkerAccountLockedException(DateTime lockedUntilUtc) : Exception("Too many failed attempts. Try again later.")
{
    public DateTime LockedUntilUtc { get; } = lockedUntilUtc;
}

public sealed class WorkerNotFoundException() : Exception("Worker not found.");
