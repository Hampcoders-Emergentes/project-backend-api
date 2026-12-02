using Hampcoders.Electrolink.API.IAM.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.IAM.Domain.Model.Entities;
using Hampcoders.Electrolink.API.IAM.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.IAM.Infrastructure.Persistence.EFC.Configuration.Extensions;

public static class ModelBuilderExtensions
{
    public static void ApplyIamConfiguration(this ModelBuilder builder)
    {
        builder.Entity<User>().HasKey(u => u.Id);

        builder.Entity<User>()
            .Property(u => u.Id)
            .HasConversion(
                id => id.Value,
                value => UserId.From(value))
            .IsRequired()
            .ValueGeneratedOnAdd();

        builder.Entity<User>()
            .Property(u => u.PasswordHash)
            .HasConversion(
                ph => ph.Value,
                value => HashedPassword.FromHash(value))
            .HasColumnName("PasswordHash")
            .IsRequired();

        builder.Entity<User>().Property(u => u.FailedSignInAttempts).HasColumnName("failed_sign_in_attempts");
        builder.Entity<User>().Property(u => u.SignInLockedUntilUtc).HasColumnName("sign_in_locked_until_utc");

        builder.Entity<User>()
            .OwnsOne(u => u.Email, e =>
            {
                e.WithOwner()
                    .HasForeignKey("Id");
                e.HasKey("Id");

                e.Property(x => x.Value)
                    .HasColumnName("Email")
                    .IsRequired();

                e.HasIndex(x => x.Value)
                    .IsUnique();
            });

        builder.Entity<User>()
            .OwnsOne(u => u.PasswordResetToken, prt =>
            {
                prt.WithOwner().HasForeignKey("Id");
                prt.Property(x => x.Value)
                    .HasColumnName("password_reset_token")
                    .HasMaxLength(100);
                prt.Property(x => x.ExpiresAt)
                    .HasColumnName("password_reset_token_expires_at");
            });
    
        builder.Entity<User>()
            .OwnsOne(u => u.Worker, w =>
            {
                w.WithOwner().HasForeignKey("Id");
                w.Property(x => x.Dni).HasColumnName("worker_dni").HasMaxLength(8).IsRequired();
                w.Property(x => x.StoreId).HasColumnName("worker_store_id").HasMaxLength(64).IsRequired();
                w.Property(x => x.FullName).HasColumnName("worker_full_name").HasMaxLength(120).IsRequired();
                w.Property(x => x.PinHash).HasColumnName("worker_pin_hash").HasMaxLength(100).IsRequired();
                w.Property(x => x.FailedPinAttempts).HasColumnName("worker_failed_pin_attempts");
                w.Property(x => x.LockedUntilUtc).HasColumnName("worker_locked_until_utc");
                w.Property(x => x.ProvisionedByUserId).HasColumnName("worker_provisioned_by").HasMaxLength(64).IsRequired();
                w.Property(x => x.ProvisionedAtUtc).HasColumnName("worker_provisioned_at_utc");
                w.Property(x => x.RoleLabel).HasColumnName("worker_role_label").HasMaxLength(60);
                w.HasIndex(x => x.Dni).IsUnique();
                w.HasIndex(x => x.StoreId);
            });
        // Optional owned type with required columns: only workers have the credential.
        builder.Entity<User>().Navigation(u => u.Worker).IsRequired(false);

        builder.Entity<StoreWorkerInvite>(i =>
        {
            i.ToTable("store_worker_invites");
            i.HasKey(x => x.Id);
            i.Property(x => x.Id).HasMaxLength(60);
            i.Property(x => x.StoreId).HasMaxLength(64).IsRequired();
            i.Property(x => x.Code).HasMaxLength(StoreWorkerInvite.MaxCodeLength).IsRequired();
            i.Property(x => x.CreatedByUserId).HasMaxLength(64).IsRequired();
            i.Ignore(x => x.QrPayload);
            i.HasIndex(x => x.Code).IsUnique();
            i.HasIndex(x => new { x.StoreId, x.RevokedAtUtc });
        });

        builder.Entity<RefreshToken>(rt =>
        {
            rt.ToTable("refresh_tokens");
            rt.HasKey(x => x.Id);
            rt.Property(x => x.Id).HasMaxLength(60);
            rt.Property(x => x.UserId)
                .HasConversion(id => id.Value, value => UserId.From(value))
                .HasMaxLength(60)
                .IsRequired();
            rt.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            rt.Property(x => x.ReplacedByTokenHash).HasMaxLength(128);
            rt.HasIndex(x => x.TokenHash).IsUnique();
            rt.HasIndex(x => x.UserId);
        });
    }
}
