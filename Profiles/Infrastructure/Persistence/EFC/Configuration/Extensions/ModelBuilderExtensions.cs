using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.Profiles.Domain.Model.ValueObjects;
using Hampcoders.Electrolink.API.Shared.Domain.Model.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Hampcoders.Electrolink.API.Profiles.Infrastructure.Persistence.EFC.Configuration.Extensions;

public static class ModelBuilderExtensions
{
    // ── Conversores reutilizables ──────────────────────────────────────────
    private static readonly ValueConverter<ProfileId, string> ProfileIdConverter =
        new(id => id.Value, raw => ProfileId.From(raw));

    private static readonly ValueConverter<UserId, string> UserIdConverter =
        new(id => id.Value, raw => UserId.From(raw));

    private const string ProfileIdFk = "profile_id";

    public static void ApplyProfilesConfiguration(this ModelBuilder builder)
    {
        builder.Entity<Profile>(b =>
        {
            b.HasKey(p => p.ProfileId);
            b.Property(p => p.ProfileId)
                .HasConversion(ProfileIdConverter)
                .HasColumnName(ProfileIdFk)   // <-- nombre explícito en la PK
                .IsRequired();

            b.Property(p => p.UserId)
                .HasConversion(UserIdConverter)
                .HasColumnName("user_id")
                .IsRequired();

            b.Property(p => p.Status)
                .HasConversion<string>()
                .HasColumnName("status")
                .IsRequired();

            b.OwnsOne(p => p.Photo, ph =>
            {
                ph.WithOwner().HasForeignKey(ProfileIdFk);
                ph.Property(ph2 => ph2.PublicUrl)
                    .HasColumnName("photo_public_url")
                    .HasMaxLength(500);
                ph.Property(ph2 => ph2.ProviderId)
                    .HasColumnName("photo_provider_id")
                    .HasMaxLength(500);
                ph.Property(ph2 => ph2.UploadedAt)
                    .HasColumnName("photo_uploaded_at");
            });

            b.OwnsOne(p => p.PersonalData, n =>
            {
                n.WithOwner().HasForeignKey(ProfileIdFk); 

                n.Property(pd => pd.FirstName).HasColumnName("first_name").IsRequired();
                n.Property(pd => pd.LastName).HasColumnName("last_name").IsRequired();

                n.OwnsOne(pd => pd.PhoneNumber, pn =>
                {
                    pn.WithOwner().HasForeignKey(ProfileIdFk);
                    pn.Property(v => v.Value)
                        .HasColumnName("phone_number")
                        .IsRequired();
                });

                n.OwnsOne(pd => pd.Dni, d =>
                {
                    d.WithOwner().HasForeignKey(ProfileIdFk);
                    d.Property(v => v.Value)
                        .HasColumnName("dni")
                        .IsRequired();
                });

                n.OwnsOne(pd => pd.DateOfBirth, db =>
                {
                    db.WithOwner().HasForeignKey(ProfileIdFk);
                    db.Property(v => v.Value)
                        .HasColumnName("date_of_birth")
                        .IsRequired();
                });

                n.OwnsOne(pd => pd.Address, a =>
                {
                    a.WithOwner().HasForeignKey(ProfileIdFk);
                    a.Property(s => s.Street);
                    a.Property(s => s.Number);
                    a.Property(s => s.District);
                    a.Property(s => s.City);
                    a.Property(s => s.PostalCode);
                    a.Property(s => s.Country);
                });
            });
        });
    }
}
