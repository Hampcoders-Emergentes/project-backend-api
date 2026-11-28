using Hampcoders.Electrolink.API.IAM.Domain.Model.Events;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;

public class User : BaseAggregateRoot
{
    public UserId Id { get; private set; }
    public Email Email { get; private set; }
    public HashedPassword PasswordHash { get; private set; }
    public AccessRole Role { get; private set; }
    public EUserStatus Status { get; private set; }
    public PasswordResetToken? PasswordResetToken { get; private set; }
    /// <summary>Set only for workers (role WORKER): their DNI + PIN credential and store.</summary>
    public WorkerCredential? Worker { get; private set; }
    private User() { }

    public static User Create(Email email, HashedPassword passwordHash, AccessRole role)
    {
        var user = new User
        {
            Id = UserId.NewUserId(),
            Email = email,
            PasswordHash = passwordHash,
            Role = role,
            Status = EUserStatus.Active
        };

        user.RaiseDomainEvent(new UserRegisteredEvent(user.Id.Value, user.Email.Value, DateTime.UtcNow, user.Role.ToString(), user.Role.ToString()));

        return user;
    }

    public void UpdatePasswordHash(HashedPassword newPasswordHash)
    {
        PasswordHash = newPasswordHash;
        RaiseDomainEvent(new UserPasswordChangedEvent(Id.Value, DateTime.UtcNow));
    }

    public void RecordSignIn()
    {
        RaiseDomainEvent(new UserSignedInEvent(Id.Value, DateTime.UtcNow));
    }

    public void Suspend(string reason)
    {
        if (Status == EUserStatus.Suspended) return;
        Status = EUserStatus.Suspended;
        RaiseDomainEvent(new UserAccountSuspendedEvent(Id.Value, reason, DateTime.UtcNow));
    }

    /// <summary>
    ///     Reactivates the account. For a worker this also clears the PIN lockout and the failed-attempt counter: a manager who
    ///     reactivates a worker expects them to be able to sign in at once.
    /// </summary>
    public void Activate()
    {
        Worker?.ClearLockout();
        if (Status == EUserStatus.Active) return;
        Status = EUserStatus.Active;
        RaiseDomainEvent(new UserAccountActivatedEvent(Id.Value, DateTime.UtcNow));
    }

    /// <summary>
    ///     Issues a new reset secret (replacing any previous one). The secret travels only in the raised event,
    ///     which is delivered in memory to the notifier; the aggregate keeps its hash.
    /// </summary>
    public void RequestPasswordReset()
    {
        var now = DateTime.UtcNow;
        var (token, secret) = PasswordResetToken.Issue(now);
        PasswordResetToken = token;
        RaiseDomainEvent(new PasswordResetRequestedEvent(Id.Value, Email.Value, secret, token.ExpiresAt, now));
    }

    /// <summary>Consumes the reset secret: valid once, before it expires.</summary>
    public void ResetPassword(string token, string newPasswordHash)
    {
        if (PasswordResetToken == null || !PasswordResetToken.IsValid(token, DateTime.UtcNow))
            throw new ArgumentException("Reset token is invalid or expired.");

        PasswordHash = HashedPassword.FromHash(newPasswordHash);
        PasswordResetToken = null;
        RaiseDomainEvent(new PasswordResetEvent(Id.Value, DateTime.UtcNow));
    }

    /// <summary>Synthetic, non-routable login identity of worker accounts (they never sign in with an email).</summary>
    public static Email WorkerEmail(string dni) => Email.From($"worker-{WorkerCredential.NormalizeDni(dni)}@workers.electrolink.invalid");

    /// <summary>
    ///     Provisions a store worker (US35). The password hash must be unusable (random): workers authenticate only with
    ///     their DNI and PIN. No profile is created for workers.
    /// </summary>
    public static User ProvisionWorker(string dni, string fullName, string storeId, string pinHash, HashedPassword unusablePassword,
        UserId provisionedBy, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(storeId)) throw new ArgumentException("storeId is required.");
        var user = new User
        {
            Id = UserId.NewUserId(),
            Email = WorkerEmail(dni),
            PasswordHash = unusablePassword,
            Role = AccessRole.Worker,
            Status = EUserStatus.Active,
            Worker = WorkerCredential.Issue(dni, storeId, fullName, pinHash, provisionedBy.Value, nowUtc)
        };
        user.RaiseDomainEvent(new WorkerProvisionedEvent(user.Id.Value, storeId, provisionedBy.Value, nowUtc));
        return user;
    }

    /// <summary>Applies the outcome of a PIN check: success resets the counter; failures lock the account after 5 attempts.</summary>
    /// <exception cref="Exceptions.WorkerAccountLockedException">The credential is (or just became) locked.</exception>
    public bool CompletePinSignIn(bool pinMatches, DateTime nowUtc)
    {
        var worker = Worker ?? throw new InvalidOperationException("Only worker accounts sign in with a PIN.");
        if (worker.IsLocked(nowUtc)) throw new Exceptions.WorkerAccountLockedException(worker.LockedUntilUtc!.Value);
        if (!pinMatches)
        {
            worker.RecordFailure(nowUtc);
            if (worker.IsLocked(nowUtc)) throw new Exceptions.WorkerAccountLockedException(worker.LockedUntilUtc!.Value);
            return false;
        }
        worker.RecordSuccess();
        RaiseDomainEvent(new UserSignedInEvent(Id.Value, nowUtc));
        return true;
    }

    /// <summary>Manager action: new PIN, unlocks the credential.</summary>
    public void ResetWorkerPin(string pinHash) =>
        (Worker ?? throw new InvalidOperationException("Not a worker account.")).ReplacePin(pinHash);

    public void RenameWorker(string fullName) => (Worker ?? throw new InvalidOperationException("Not a worker account.")).Rename(fullName);
}
