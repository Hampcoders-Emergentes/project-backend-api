using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Microsoft.EntityFrameworkCore;
namespace Hampcoders.Electrolink.API.AlertManagement.Infrastructure;

public static class AlertMapping
{
    public static void MapAlerts(this ModelBuilder model)
    {
        var a = model.Entity<Alert>();
        a.ToTable("alerts", "alert_management"); a.HasKey(x => x.Id);
        a.Property(x => x.Id).HasMaxLength(70);
        // Null for alerts reported by hand: they have no triggering reading.
        a.Property(x => x.BindingId).HasMaxLength(40); a.Property(x => x.ReadingId).HasMaxLength(100);
        a.Property(x => x.Source).HasMaxLength(20).IsRequired().HasDefaultValue(AlertSource.Telemetry);
        a.Property(x => x.ReportCategory).HasMaxLength(30); a.Property(x => x.Description).HasMaxLength(1000);
        a.Property(x => x.ReportedByWorkerCode).HasMaxLength(60); a.Property(x => x.ReportedByWorkerName).HasMaxLength(120);
        a.Property(x => x.OnDutyWorkerCode).HasMaxLength(60); a.Property(x => x.OnDutyWorkerName).HasMaxLength(120);
        a.Property(x => x.OnDutyShiftId).HasMaxLength(60); a.Property(x => x.OnDutyAssignedByUserId).HasMaxLength(100);
        a.Property(x => x.UsesDefaultThresholds).HasDefaultValue(false);
        a.Property(x => x.AssignedTechnicianId).HasMaxLength(100); a.Property(x => x.AssignedTechnicianName).HasMaxLength(120);
        a.Property(x => x.AssignedByUserId).HasMaxLength(100); a.Property(x => x.ResolvedByUserId).HasMaxLength(100);
        a.Property(x => x.ResolutionNotes).HasMaxLength(1000);
        a.Property(x => x.EquipmentId).HasMaxLength(42).IsRequired(); a.Property(x => x.OwnerUserId).HasMaxLength(100).IsRequired();
        a.Property(x => x.AnomalyType).HasMaxLength(80).IsRequired(); a.Property(x => x.DetectionSeverity).HasMaxLength(30).IsRequired();
        a.Property(x => x.Severity).HasMaxLength(30).IsRequired(); a.Property(x => x.Status).HasMaxLength(30).IsRequired();
        a.Property(x => x.AcknowledgedByUserId).HasMaxLength(100);
        a.HasIndex(x => new { x.BindingId, x.ReadingId }).IsUnique();
        a.HasIndex(x => new { x.EquipmentId, x.CreatedAtUtc });
        a.HasOne<EquipmentMeasurement>().WithMany().HasForeignKey(x => new { x.BindingId, x.ReadingId }).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        a.HasOne<ElectricalEquipment>().WithMany().HasForeignKey(x => x.EquipmentId).OnDelete(DeleteBehavior.Restrict);
        a.Ignore(x => x.IsCritical); a.Ignore(x => x.IsCriticalLeakage); a.Ignore(x => x.IsActive); a.Ignore(x => x.LastSeenAtUtc);
        // Detections folded into an active alert during the duplicate-alert cooldown.
        a.Property(x => x.RepeatCount).HasDefaultValue(0);
        // Further staff reports of a manual incident, stored as a JSON array on the alert row.
        a.OwnsMany(x => x.AttachedReports, r =>
        {
            r.ToJson("AttachedReports");
            r.Property(x => x.ReportId).HasMaxLength(40);
            r.Property(x => x.Category).HasMaxLength(30);
            r.Property(x => x.Description).HasMaxLength(1000);
            r.Property(x => x.ReportedByWorkerCode).HasMaxLength(60);
            r.Property(x => x.ReportedByWorkerName).HasMaxLength(120);
        });
        a.Property(x => x.ReportId).HasMaxLength(40);
        // Report photos live in their own table (rows are only inserted, so parallel uploads never overwrite each other) and are
        // loaded with every alert.
        a.HasMany(x => x.Photos).WithOne().HasForeignKey(p => p.AlertId).OnDelete(DeleteBehavior.Cascade);
        a.Navigation(x => x.Photos).AutoInclude().UsePropertyAccessMode(PropertyAccessMode.Field);
        a.HasIndex(x => new { x.Status, x.Severity, x.CreatedAtUtc });
        // Change stream position (GET .../alerts/changes?afterSequence=); 0 for rows last changed before sequencing.
        a.Property(x => x.Sequence).HasDefaultValue(0L);
        a.HasIndex(x => x.Sequence);

        var reports = model.Entity<ManualReportRecord>();
        reports.ToTable("manual_reports", "alert_management"); reports.HasKey(x => x.Id);
        reports.Property(x => x.Id).HasMaxLength(40);
        reports.Property(x => x.AlertId).HasMaxLength(70).IsRequired();
        reports.Property(x => x.StoreId).HasMaxLength(38).IsRequired();
        reports.Property(x => x.SubmittedByUserId).HasMaxLength(100).IsRequired();
        reports.Property(x => x.ContentFingerprint).HasMaxLength(64).IsRequired();
        // Idempotency-Key of the request: one report per submitter and key in a store, also across server restarts.
        reports.Property(x => x.ClientRequestKey).HasMaxLength(128);
        reports.HasIndex(x => new { x.StoreId, x.SubmittedByUserId, x.ClientRequestKey }).IsUnique()
            .HasFilter("\"ClientRequestKey\" IS NOT NULL");
        reports.HasIndex(x => x.AlertId);
        reports.HasOne<Alert>().WithMany().HasForeignKey(x => x.AlertId).OnDelete(DeleteBehavior.Cascade);
        reports.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);

        var photos = model.Entity<ReportPhoto>();
        photos.ToTable("report_photos", "alert_management"); photos.HasKey(x => x.Id);
        photos.Property(x => x.Id).HasMaxLength(40);
        photos.Property(x => x.AlertId).HasMaxLength(70).IsRequired();
        photos.Property(x => x.ReportId).HasMaxLength(40).IsRequired();
        photos.Property(x => x.StoreId).HasMaxLength(38).IsRequired();
        photos.Property(x => x.ProviderId).HasMaxLength(255).IsRequired();
        photos.Property(x => x.Format).HasMaxLength(10).IsRequired();
        photos.Property(x => x.UploadedByUserId).HasMaxLength(100).IsRequired();
        photos.HasIndex(x => x.ProviderId).IsUnique();
        photos.HasIndex(x => new { x.ReportId, x.UploadedAtUtc });
        photos.HasOne<ManualReportRecord>().WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);

        var uploads = model.Entity<ReportPhotoUpload>();
        uploads.ToTable("report_photo_uploads", "alert_management"); uploads.HasKey(x => x.ProviderId);
        uploads.Property(x => x.ProviderId).HasMaxLength(255);
        uploads.Property(x => x.ReportId).HasMaxLength(40).IsRequired();
        uploads.Property(x => x.StoreId).HasMaxLength(38).IsRequired();
        uploads.Property(x => x.IssuedToUserId).HasMaxLength(100).IsRequired();
        uploads.HasIndex(x => new { x.ReportId, x.IssuedAtUtc });
        uploads.HasIndex(x => new { x.RegisteredAtUtc, x.IssuedAtUtc });
        uploads.HasOne<ManualReportRecord>().WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);

        var archives = model.Entity<AlertArchive>();
        archives.ToTable("alert_archives", "alert_management"); archives.HasKey(x => new { x.UserId, x.AlertId });
        archives.Property(x => x.UserId).HasMaxLength(100);
        archives.Property(x => x.AlertId).HasMaxLength(70);
        archives.HasIndex(x => x.AlertId);
        archives.HasOne<Alert>().WithMany().HasForeignKey(x => x.AlertId).OnDelete(DeleteBehavior.Cascade);

        var sequences = model.Entity<StoreAlertSequence>();
        sequences.ToTable(AlertSequencer.Table, AlertSequencer.Schema); sequences.HasKey(x => x.StoreId);
        sequences.Property(x => x.StoreId).HasColumnName("store_id").HasMaxLength(38);
        sequences.Property(x => x.LastSequence).HasColumnName("last_sequence");
        sequences.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
    }
}
