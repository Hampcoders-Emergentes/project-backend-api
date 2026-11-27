using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;

namespace Hampcoders.Electrolink.API.Profiles.Interfaces.ACL;

/// <param name="IsConfigured">False when the default order applies.</param>
public sealed record ChannelOrder(IReadOnlyList<string> Channels, bool IsConfigured);

/// <summary>Public ACL of Profiles: the alert channel order chosen by a user (US36), or the default order.</summary>
public interface IChannelPreferenceFacade
{
    Task<ChannelOrder> OrderFor(UserId user, CancellationToken ct);
}

public sealed class ChannelPreferenceFacade(IChannelPreferenceRepository preferences) : IChannelPreferenceFacade
{
    public async Task<ChannelOrder> OrderFor(UserId user, CancellationToken ct) =>
        await preferences.Find(user.Value, ct) is { } p ? new(p.Order, true) : new(AlertChannels.DefaultOrder, false);
}
