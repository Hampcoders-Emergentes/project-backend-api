using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.StoreAssets.Infrastructure.Persistence;

public static class StoreAssetsMapping
{
    /// <summary>Stores, areas and equipment (with their thresholds) in the default store_management schema.</summary>
    public static void MapStoreAssets(this ModelBuilder model)
    {
        var stores = model.Entity<Store>();
        stores.ToTable("stores");
        stores.HasKey(s => s.Id);
        stores.Property(s => s.Id).HasMaxLength(38);
        stores.Property(s => s.Name).HasMaxLength(120).IsRequired();
        stores.Property(s => s.Address).HasMaxLength(300).IsRequired();
        stores.Property(s => s.OwnerUserId).HasConversion(id => id.Value, value => UserId.From(value)).HasMaxLength(100).IsRequired();
        stores.HasIndex(s => new { s.OwnerUserId, s.Id });
        stores.Property(s => s.LayoutWidth).HasDefaultValue(Store.DefaultLayoutWidth);
        stores.Property(s => s.LayoutHeight).HasDefaultValue(Store.DefaultLayoutHeight);
        // Soft-deleted stores, areas and equipment are invisible to every query; their history rows stay in place.
        stores.HasQueryFilter(s => s.DeletedAtUtc == null);
        var areas = model.Entity<StoreArea>();
        areas.ToTable("areas");
        areas.HasKey(a => a.Id);
        areas.Property(a => a.Id).HasMaxLength(37);
        areas.Property(a => a.StoreId).HasMaxLength(38).IsRequired();
        areas.Property(a => a.Name).HasMaxLength(120).IsRequired();
        areas.HasOne<Store>().WithMany().HasForeignKey(a => a.StoreId).OnDelete(DeleteBehavior.Restrict);
        areas.HasQueryFilter(a => a.DeletedAtUtc == null);
        var equipment = model.Entity<ElectricalEquipment>();
        equipment.ToTable("equipment");
        equipment.HasKey(e => e.Id);
        equipment.Property(e => e.Id).HasMaxLength(42);
        equipment.Property(e => e.AreaId).HasMaxLength(37).IsRequired();
        equipment.Property(e => e.Name).HasMaxLength(120).IsRequired();
        equipment.HasOne<StoreArea>().WithMany().HasForeignKey(e => e.AreaId).OnDelete(DeleteBehavior.Restrict);
        equipment.OwnsOne(e => e.Thresholds, t =>
        {
            t.Property(x => x.NominalVoltage); t.Property(x => x.MaxConsumptionWatts);
            t.Property(x => x.MaxCurrentAmps); t.Property(x => x.MinPowerFactor);
            t.Property(x => x.NominalFrequency); t.Property(x => x.DisconnectionThresholdMin);
            t.Property(x => x.NormalLimitAmps); t.Property(x => x.AlertLimitAmps);
            t.Property(x => x.WarningTemperatureCelsius); t.Property(x => x.MaxTemperatureCelsius);
        });
        equipment.Navigation(e => e.Thresholds).IsRequired();
        equipment.Ignore(e => e.Placement);
        equipment.HasQueryFilter(e => e.DeletedAtUtc == null);
    }
}
