using Hampcoders.Electrolink.API.Notifications.Application;
using Hampcoders.Electrolink.API.Profiles.Interfaces.ACL;
using Hampcoders.Electrolink.API.StoreAssets.Interfaces.ACL;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Dispatch;

/// <summary>Store owner's preferred channel order, through the Store Assets and Profiles ACLs.</summary>
public sealed class ChannelOrderAdapter(IStoreAccessFacade stores, IChannelPreferenceFacade preferences) : IChannelOrderPort
{
    private static readonly IReadOnlyList<string> Default = ["EMAIL", "SMS", "WEBHOOK"];

    public async Task<IReadOnlyList<string>> OrderFor(string storeId, CancellationToken ct) =>
        await stores.OwnerOf(storeId, ct) is { } owner ? (await preferences.OrderFor(owner, ct)).Channels : Default;
}
