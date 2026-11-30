using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.Notifications.Infrastructure.Persistence;

public static class NotificationsMapping
{
    /// <summary>Store notification routes and the external alert dispatch queue.</summary>
    public static void MapNotifications(this ModelBuilder model)
    {
        var preferences = model.Entity<StoreNotificationPreference>();
        preferences.ToTable("notification_preferences");
        preferences.HasKey(p => p.Id);
        preferences.Property(p => p.Id).HasMaxLength(42);
        preferences.Property(p => p.StoreId).HasMaxLength(38).IsRequired();
        preferences.Property(p => p.Channel).HasMaxLength(30).IsRequired();
        preferences.Property(p => p.Destination).HasMaxLength(254);
        preferences.Property(p => p.RecipientRole).HasMaxLength(30).IsRequired();
        preferences.Property(p => p.RecipientName).HasMaxLength(120);
        preferences.Property(p => p.UrgencyLevels).HasMaxLength(60).IsRequired();
        preferences.Ignore(p => p.Urgencies);
        preferences.HasIndex(p => p.StoreId);
        preferences.HasOne<Store>().WithMany().HasForeignKey(p => p.StoreId).OnDelete(DeleteBehavior.Cascade);

        var d = model.Entity<AlertDispatch>();
        d.ToTable("alert_dispatches", "alert_management"); d.HasKey(x => x.Id);
        d.Property(x => x.Id).HasMaxLength(41);
        d.Property(x => x.AlertId).HasMaxLength(70).IsRequired(); d.Property(x => x.StoreId).HasMaxLength(38).IsRequired();
        d.Property(x => x.Channel).HasMaxLength(30).IsRequired(); d.Property(x => x.Destination).HasMaxLength(254).IsRequired();
        d.Property(x => x.Status).HasMaxLength(20).IsRequired(); d.Property(x => x.LastError).HasMaxLength(500);
        d.Property(x => x.RerouteReason).HasMaxLength(300);
        d.HasIndex(x => new { x.AlertId, x.Channel, x.Destination }).IsUnique();
        d.HasIndex(x => new { x.Status, x.NextAttemptAtUtc });
        d.HasOne<Alert>().WithMany().HasForeignKey(x => x.AlertId).OnDelete(DeleteBehavior.Restrict);

        // n8n webhook outbox (transactional: written with the change that produced the event).
        var w = model.Entity<WebhookDelivery>();
        w.ToTable("webhook_deliveries", "notifications");
        w.HasKey(x => x.Id);
        w.Property(x => x.Id).HasMaxLength(40);
        w.Property(x => x.EventName).HasMaxLength(64).IsRequired();
        w.Property(x => x.StoreId).HasMaxLength(64);
        w.Property(x => x.SubjectId).HasMaxLength(70);
        w.HasIndex(x => x.SubjectId);
        w.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
        w.Property(x => x.Status).HasMaxLength(16).IsRequired();
        w.Property(x => x.LastError).HasMaxLength(500);
        w.HasIndex(x => new { x.Status, x.NextAttemptAtUtc });
    }
}
