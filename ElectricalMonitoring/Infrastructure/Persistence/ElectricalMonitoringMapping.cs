using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Persistence;

public static class ElectricalMonitoringMapping
{
    /// <summary>Sensor-to-equipment bindings and their measurements (store_management schema).</summary>
    public static void MapElectricalMonitoring(this ModelBuilder model)
    {
        var bindings = model.Entity<EquipmentDeviceBinding>();
        bindings.ToTable("device_bindings");
        bindings.HasKey(b => b.Id);
        bindings.Property(b => b.Id).HasMaxLength(40);
        bindings.Property(b => b.EquipmentId).HasMaxLength(42).IsRequired();
        bindings.Property(b => b.OwnerUserId).HasConversion(id => id.Value, value => UserId.From(value)).HasMaxLength(100).IsRequired();
        bindings.Property(b => b.DeviceId).HasMaxLength(100).IsRequired();
        bindings.Property(b => b.SerialNumber).HasMaxLength(200).IsRequired();
        bindings.Ignore(b => b.IsActive);
        // One active binding per equipment and per sensor; unbound rows are kept for history.
        bindings.HasIndex(b => b.EquipmentId).IsUnique().HasFilter("\"UnlinkedAtUtc\" IS NULL");
        bindings.HasIndex(b => b.DeviceId).IsUnique().HasFilter("\"UnlinkedAtUtc\" IS NULL");
        bindings.HasOne<Device>().WithMany().HasForeignKey(b => b.DeviceId).OnDelete(DeleteBehavior.Restrict);
        bindings.HasOne<ElectricalEquipment>().WithMany().HasForeignKey(b => b.EquipmentId).OnDelete(DeleteBehavior.Restrict);
        var measurements = model.Entity<EquipmentMeasurement>();
        measurements.ToTable("measurements");
        measurements.HasKey(r => new { r.BindingId, r.ReadingId });
        measurements.Property(r => r.BindingId).HasMaxLength(40);
        measurements.Property(r => r.ReadingId).HasMaxLength(100);
        measurements.Property(r => r.Source).HasMaxLength(30).IsRequired();
        measurements.Property(r => r.TimestampBasis).HasMaxLength(30).IsRequired();
        measurements.Property(r => r.AnomalyType).HasMaxLength(80);
        measurements.Property(r => r.Severity).HasMaxLength(30);
        measurements.HasIndex(r => new { r.BindingId, r.CapturedAtUtc });
        measurements.HasOne<EquipmentDeviceBinding>().WithMany().HasForeignKey(r => r.BindingId).OnDelete(DeleteBehavior.Restrict);
    }
}
