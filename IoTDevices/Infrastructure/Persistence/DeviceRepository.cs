using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Repositories;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Hampcoders.Electrolink.API.IoTDevices.Infrastructure.Persistence;

public sealed class DeviceRepository(ElectroLinkDbContext context) : IDeviceRepository
{
    public Task<Device?> FindAsync(string deviceId, CancellationToken ct) =>
        context.Devices.SingleOrDefaultAsync(d => d.Id == deviceId, ct);

    public Task<Device?> FindOwnedAsync(UserId owner, string storeId, string deviceId, CancellationToken ct) =>
        context.Devices.SingleOrDefaultAsync(d => d.Id == deviceId && d.OwnerUserId == owner && d.StoreId == storeId, ct);

    public async Task<IReadOnlyList<Device>> ListByStoreAsync(UserId owner, string storeId, CancellationToken ct) =>
        await context.Devices.AsNoTracking().Where(d => d.OwnerUserId == owner && d.StoreId == storeId)
            .OrderBy(d => d.SerialNumber).ToListAsync(ct);

    public async Task<IReadOnlyList<Device>> SilentOnlineAsync(DateTime lastSeenBeforeUtc, int take, CancellationToken ct) =>
        await context.Devices.Where(d => d.ConnectionState == DeviceConnectionState.Online && d.LastSeenAtUtc < lastSeenBeforeUtc)
            .OrderBy(d => d.LastSeenAtUtc).Take(take).ToListAsync(ct);

    public void Add(Device device) => context.Devices.Add(device);

    public async Task Save(CancellationToken ct)
    {
        try { await context.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { throw new DeviceConflictException(); }
    }
}
