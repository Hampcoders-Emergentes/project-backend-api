using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.IoTDevices.Infrastructure.Persistence;

public static class DeviceMapping
{
    public const string Schema = "iot_device_management";

    public static void MapIoTDevices(this ModelBuilder modelBuilder)
    {
        var devices = modelBuilder.Entity<Device>();
        devices.ToTable("devices", Schema);
        devices.HasKey(d => d.Id);
        devices.Property(d => d.Id).HasMaxLength(36);
        devices.Property(d => d.OwnerUserId).HasConversion(id => id.Value, value => UserId.From(value)).HasMaxLength(100).IsRequired();
        devices.Property(d => d.StoreId).HasMaxLength(38).IsRequired();
        devices.Property(d => d.SerialNumber).HasMaxLength(Device.SerialMaxLength).IsRequired();
        devices.Property(d => d.FirmwareVersion).HasMaxLength(Device.FirmwareMaxLength);
        devices.Property(d => d.KeyHash).HasMaxLength(64).IsRequired();
        devices.Property(d => d.KeySecretProtected).HasMaxLength(200);
        devices.Property(d => d.Status).HasMaxLength(20).IsRequired();
        devices.Property(d => d.ConnectionState).HasMaxLength(20).IsRequired();
        devices.HasIndex(d => d.SerialNumber).IsUnique();
        devices.HasIndex(d => new { d.OwnerUserId, d.StoreId });
        // The connectivity sweep scans online devices by last heartbeat.
        devices.HasIndex(d => new { d.ConnectionState, d.LastSeenAtUtc });
        devices.HasOne<Hampcoders.Electrolink.API.StoreAssets.Domain.Model.Store>().WithMany().HasForeignKey(d => d.StoreId).OnDelete(DeleteBehavior.Restrict);
    }
}
