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

/// <summary>
///     US37 S3: too many wrong passwords on a manager (email + password) account; sign-in is refused until
///     <see cref="LockedUntilUtc"/>, even with the right password.
/// </summary>
public sealed class AccountLockedException(DateTime lockedUntilUtc) : Exception("Too many failed attempts. Try again later.")
{
    public DateTime LockedUntilUtc { get; } = lockedUntilUtc;
}
