using Hampcoders.Electrolink.API.Shared.Domain.Model;
namespace Hampcoders.Electrolink.API.Notifications.Domain.Model;

/// <summary>
///     Queued delivery of one alert to one external fallback route (email, SMS). Written in the same
///     transaction as the alert, then delivered by a background worker with retries.
/// </summary>
public sealed class AlertDispatch
{
    public const int MaxAttempts = 5;
    public static readonly DeliveryRetryPolicy Retry = new(MaxAttempts, TimeSpan.FromSeconds(30), TimeSpan.FromHours(1));
    public const string Pending = "PENDING";
    public const string Sent = "SENT";
    public const string Failed = "FAILED";
    /// <summary>Fallback route waiting for the previous tier to fail (US17 S2).</summary>
    public const string Standby = "STANDBY";
    /// <summary>No real provider is configured for the channel: the message was only logged, nothing left the server.</summary>
    public const string SkippedUnconfigured = "SKIPPED_UNCONFIGURED";

    public string Id { get; private set; } = null!;
    public string AlertId { get; private set; } = null!;
    public string StoreId { get; private set; } = null!;
    public string Channel { get; private set; } = null!;
    public string Destination { get; private set; } = null!;
    public string Status { get; private set; } = Pending;
    public int Attempts { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime NextAttemptAtUtc { get; private set; }
    public DateTime? SentAtUtc { get; private set; }
    public string? LastError { get; private set; }
    /// <summary>0 = primary channel; higher tiers are fallbacks activated in order when the previous tier fails.</summary>
    public int Tier { get; private set; }
    public bool IsCritical { get; private set; }
    /// <summary>Why this fallback was activated (reroute log).</summary>
    public string? RerouteReason { get; private set; }
    public DateTime? ActivatedAtUtc { get; private set; }
    private AlertDispatch() { }

    public static AlertDispatch Queue(string alertId, string storeId, string channel, string destination, DateTime nowUtc,
        int tier = 0, bool isCritical = false)
    {
        if (string.IsNullOrWhiteSpace(alertId) || string.IsNullOrWhiteSpace(storeId) || string.IsNullOrWhiteSpace(channel)
            || string.IsNullOrWhiteSpace(destination)) throw new ArgumentException("A complete dispatch route is required.");
        return new() { Id = "dispatch-" + Guid.NewGuid().ToString("N"), AlertId = alertId, StoreId = storeId, Channel = channel,
            Destination = destination, CreatedAtUtc = nowUtc, NextAttemptAtUtc = nowUtc,
            Tier = tier, IsCritical = isCritical, Status = tier == 0 ? Pending : Standby, ActivatedAtUtc = tier == 0 ? nowUtc : null };
    }

    /// <summary>Promotes a standby fallback to the delivery queue, recording why.</summary>
    public void Activate(string reason, DateTime nowUtc)
    {
        if (Status != Standby) return;
        Status = Pending;
        NextAttemptAtUtc = nowUtc;
        ActivatedAtUtc = nowUtc;
        RerouteReason = reason.Length > 300 ? reason[..300] : reason;
    }

    /// <summary>
    ///     Whether this failure should activate the next tier: a critical alert falls back right after its first failed
    ///     attempt (the channel is treated as down); other alerts only once retries are exhausted.
    /// </summary>
    public bool ShouldFallBack => Status == Failed || (IsCritical && Attempts == 1 && Status == Pending);

    public void MarkSent(DateTime nowUtc) { Status = Sent; Attempts++; SentAtUtc = nowUtc; LastError = null; }

    /// <summary>Terminal: the channel has no provider configured, so the delivery was not attempted for real.</summary>
    public void MarkSkippedUnconfigured(DateTime nowUtc)
    {
        Status = SkippedUnconfigured;
        Attempts++;
        LastError = $"No {Channel} provider is configured; the message was only written to the server log.";
        NextAttemptAtUtc = nowUtc;
    }

    /// <summary>Exponential backoff (30 s, 1 min, 2 min, ...); dead-lettered as FAILED after <see cref="MaxAttempts"/>.</summary>
    public void MarkAttemptFailed(string error, DateTime nowUtc)
    {
        Attempts++;
        LastError = error.Length > 500 ? error[..500] : error;
        if (Retry.IsExhausted(Attempts)) { Status = Failed; return; }
        NextAttemptAtUtc = Retry.NextAttemptAt(Attempts, nowUtc);
    }
}

public interface IAlertDispatchRepository
{
    void Add(AlertDispatch dispatch);
    /// <summary>Routes already queued for the alert, as (channel, destination) pairs.</summary>
    Task<List<(string Channel, string Destination)>> RoutesOf(string alertId, CancellationToken ct);
    Task<List<AlertDispatch>> Due(DateTime nowUtc, int take, CancellationToken ct);
    /// <summary>All dispatches of an alert (tracked).</summary>
    Task<List<AlertDispatch>> OfAlert(string alertId, CancellationToken ct);
    Task Save(CancellationToken ct);
}
