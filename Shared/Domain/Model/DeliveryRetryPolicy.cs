namespace Hampcoders.Electrolink.API.Shared.Domain.Model;

/// <summary>
///     Retry schedule shared by the outbound delivery queues: exponential backoff from <see cref="BaseDelay"/>
///     (doubling per attempt, capped at <see cref="MaxDelay"/>) and dead-lettering after <see cref="MaxAttempts"/>.
/// </summary>
public sealed record DeliveryRetryPolicy(int MaxAttempts, TimeSpan BaseDelay, TimeSpan MaxDelay)
{
    public bool IsExhausted(int attempts) => attempts >= MaxAttempts;

    /// <param name="attempts">Attempts made so far (at least 1).</param>
    public DateTime NextAttemptAt(int attempts, DateTime nowUtc)
    {
        var delay = BaseDelay.TotalSeconds * Math.Pow(2, Math.Max(0, attempts - 1));
        return nowUtc.AddSeconds(Math.Min(delay, MaxDelay.TotalSeconds));
    }
}
