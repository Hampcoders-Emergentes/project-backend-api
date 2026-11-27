using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.Profiles.Infrastructure.Persistence.EFC.Repositories;

public static class ChannelPreferenceMapping
{
    public static void MapChannelPreferences(this ModelBuilder model)
    {
        var p = model.Entity<ChannelPreference>();
        p.ToTable("channel_preferences");
        p.HasKey(x => x.UserId);
        p.Property(x => x.UserId).HasMaxLength(64);
        p.Property(x => x.PrimaryChannel).HasMaxLength(20).IsRequired();
        p.Property(x => x.FallbackChannelList).HasMaxLength(100).IsRequired();
        p.Ignore(x => x.FallbackChannels);
        p.Ignore(x => x.Order);
    }
}

public sealed class ChannelPreferenceRepository(ElectroLinkDbContext context) : IChannelPreferenceRepository
{
    public Task<ChannelPreference?> Find(string userId, CancellationToken ct) => context.Set<ChannelPreference>().SingleOrDefaultAsync(p => p.UserId == userId, ct);
    public void Add(ChannelPreference preference) => context.Set<ChannelPreference>().Add(preference);
    public Task Save(CancellationToken ct) => context.SaveChangesAsync(ct);
}
