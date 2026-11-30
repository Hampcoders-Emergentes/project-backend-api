using Hampcoders.Electrolink.API.IAM.Infrastructure.Persistence.EFC.Configuration.Extensions;
using Hampcoders.Electrolink.API.Profiles.Infrastructure.Persistence.EFC.Configuration.Extensions;
using Hampcoders.Electrolink.API.Subscriptions.Infrastructure.Persistence.EFC.Configuration.Extensions;
using Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration.Extensions;
using Hampcoders.Electrolink.API.StoreAssets.Infrastructure.Persistence;
using Hampcoders.Electrolink.API.IoTDevices.Infrastructure.Persistence;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Infrastructure.Persistence;
using Hampcoders.Electrolink.API.Notifications.Infrastructure.Persistence;
using Hampcoders.Electrolink.API.EnergyMaintenance.Infrastructure.Persistence;
using Hampcoders.Electrolink.API.Analytics.Infrastructure.Persistence.EFC.Reports;
using Hampcoders.Electrolink.API.Analytics.Infrastructure.Persistence.EFC.Compliance;
using Hampcoders.Electrolink.API.IAM.Infrastructure.Auditing;
using EntityFrameworkCore.CreatedUpdatedDate.Extensions;
using Hampcoders.Electrolink.API.AlertManagement.Domain;
using Hampcoders.Electrolink.API.AlertManagement.Infrastructure;
using Hampcoders.Electrolink.API.ElectricalMonitoring.Domain.Model;
using Hampcoders.Electrolink.API.IoTDevices.Domain.Model;
using Hampcoders.Electrolink.API.Notifications.Domain.Model;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Shared.Domain.Model.Entities;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.Shared.Infrastructure.Persistence.EFC.Configuration;

/// <summary>
///     The single EF Core context of the monolith. One context keeps every write of a request (telemetry + alert,
///     state change + outbox message) in one transaction. Each bounded context owns its PostgreSQL schema:
///     iam, profiles, subscriptions, platform (shared outbox/file cleanup), audit, iot_device_management,
///     alert_management, analytics and store_management (default). Schema comes only from EF Core migrations.
/// </summary>
public class ElectroLinkDbContext(DbContextOptions<ElectroLinkDbContext> options) : DbContext(options)
{
    private const string Api = "Hampcoders.Electrolink.API.";

    public DbSet<OrphanedFileDeletion> OrphanedFileDeletions => Set<OrphanedFileDeletion>();
    public DbSet<Profile> Profiles => Set<Profile>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<StoreArea> Areas => Set<StoreArea>();
    public DbSet<ElectricalEquipment> Equipment => Set<ElectricalEquipment>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<EquipmentDeviceBinding> DeviceBindings => Set<EquipmentDeviceBinding>();
    public DbSet<EquipmentMeasurement> Measurements => Set<EquipmentMeasurement>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<AlertDispatch> AlertDispatches => Set<AlertDispatch>();
    public DbSet<StoreAlertSequence> AlertSequences => Set<StoreAlertSequence>();
    public DbSet<StoreNotificationPreference> NotificationPreferences => Set<StoreNotificationPreference>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.AddCreatedUpdatedInterceptor();
        base.OnConfiguring(optionsBuilder);
    }

    /// <summary>
    ///     Every alert creation or state change gets its store's next change sequence in the same transaction
    ///     (see <see cref="AlertSequencer"/>). Joins the caller's transaction when there is one.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var alerts = AlertSequencer.PendingChanges(ChangeTracker);
        if (alerts.Count == 0) return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (Database.CurrentTransaction != null)
        {
            await AlertSequencer.StampAsync(this, alerts, cancellationToken);
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
        await AlertSequencer.StampAsync(this, alerts, cancellationToken);
        var written = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return written;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Identity, profiles, subscriptions and platform tables use snake_case names; the store-centric mappings below
        // keep their explicit table names and default column names.
        modelBuilder.ApplyIamConfiguration();
        modelBuilder.ApplyProfilesConfiguration();
        Hampcoders.Electrolink.API.Profiles.Infrastructure.Persistence.EFC.Repositories.ChannelPreferenceMapping.MapChannelPreferences(modelBuilder);
        modelBuilder.ApplySubscriptionsConfiguration();
        modelBuilder.ApplyConfiguration(new OrphanedFileDeletionConfiguration());
        modelBuilder.UseSnakeCaseNamingConvention(Api + "IAM.", Api + "Profiles.", Api + "Subscriptions.", Api + "Shared.");
        modelBuilder.UseSchemaFor(Api + "IAM.", "iam");
        modelBuilder.UseSchemaFor(Api + "Profiles.", "profiles");
        modelBuilder.UseSchemaFor(Api + "Subscriptions.", "subscriptions");
        modelBuilder.UseSchemaFor(Api + "Shared.", "platform");

        // Each bounded context maps its own tables (store_management is the default schema).
        modelBuilder.HasDefaultSchema("store_management");
        modelBuilder.MapStoreAssets();
        modelBuilder.MapKitchenOperations();
        modelBuilder.MapIoTDevices();
        modelBuilder.MapElectricalMonitoring();
        modelBuilder.MapAlerts();
        modelBuilder.MapNotifications();
        modelBuilder.MapEnergyPlanning();
        modelBuilder.MapMaintenanceCertificates();
        modelBuilder.MapTechnicians();
        modelBuilder.MapEvaluationNotices();
        modelBuilder.MapEnergyReports();
        modelBuilder.MapReportJobs();
        modelBuilder.MapComplianceRecords();
        modelBuilder.MapComplianceSignatures();
        modelBuilder.MapAuditLog();
    }
}
