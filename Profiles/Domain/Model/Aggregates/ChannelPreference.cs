namespace Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;

/// <summary>External alert channels a manager can rank (the in-app feed is always on).</summary>
public static class AlertChannels
{
    public const string Email = "EMAIL";
    public const string Sms = "SMS";
    public const string Webhook = "WEBHOOK";
    public static readonly IReadOnlyList<string> All = [Email, Sms, Webhook];
    /// <summary>Used while the user has not chosen (US36 S3).</summary>
    public static readonly IReadOnlyList<string> DefaultOrder = [Email, Sms, Webhook];
}

/// <summary>
///     Preferred alert channel of a user (US36): critical alerts go first to <see cref="PrimaryChannel"/>; the
///     <see cref="FallbackChannels"/> are used, in order, only when the previous channel fails.
/// </summary>
public sealed class ChannelPreference
{
    public string UserId { get; private set; } = null!;
    public string PrimaryChannel { get; private set; } = null!;
    /// <summary>Comma separated, ordered.</summary>
    public string FallbackChannelList { get; private set; } = "";
    public DateTime UpdatedAtUtc { get; private set; }
    private ChannelPreference() { }

    public IReadOnlyList<string> FallbackChannels => FallbackChannelList.Split(',', StringSplitOptions.RemoveEmptyEntries);
    public IReadOnlyList<string> Order => [PrimaryChannel, .. FallbackChannels];

    public static ChannelPreference Define(string userId, string primary, IReadOnlyList<string>? fallbacks, DateTime nowUtc)
    {
        var p = new ChannelPreference { UserId = userId };
        p.Change(primary, fallbacks, nowUtc);
        return p;
    }

    public void Change(string primary, IReadOnlyList<string>? fallbacks, DateTime nowUtc)
    {
        var first = Normalize(primary, "primaryChannel");
        var rest = (fallbacks ?? []).Select(f => Normalize(f, "fallbackChannels")).ToList();
        if (rest.Contains(first) || rest.Distinct().Count() != rest.Count)
            throw new ArgumentException("Each channel may appear only once across primaryChannel and fallbackChannels.");
        PrimaryChannel = first;
        FallbackChannelList = string.Join(',', rest);
        UpdatedAtUtc = nowUtc;
    }

    private static string Normalize(string? channel, string field)
    {
        var c = (channel ?? "").Trim().ToUpperInvariant();
        return AlertChannels.All.Contains(c) ? c : throw new ArgumentException($"{field} must be one of {string.Join(", ", AlertChannels.All)}.");
    }
}

public interface IChannelPreferenceRepository
{
    Task<ChannelPreference?> Find(string userId, CancellationToken ct);
    void Add(ChannelPreference preference);
    Task Save(CancellationToken ct);
}
