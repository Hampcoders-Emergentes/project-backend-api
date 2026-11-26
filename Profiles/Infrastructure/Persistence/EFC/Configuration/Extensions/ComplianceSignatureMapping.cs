using Hampcoders.Electrolink.API.Profiles.Domain.Model.Aggregates;
using Hampcoders.Electrolink.API.StoreAssets.Domain.Model;
using Microsoft.EntityFrameworkCore;

namespace Hampcoders.Electrolink.API.Profiles.Infrastructure.Persistence.EFC.Configuration.Extensions;

public static class ComplianceSignatureMapping
{
    /// <summary>Manager signatures (US40), kept next to the store they sign for.</summary>
    public static void MapComplianceSignatures(this ModelBuilder model)
    {
        var s = model.Entity<ComplianceSignature>();
        s.ToTable("compliance_signatures", "store_management"); s.HasKey(x => x.Id);
        s.Property(x => x.Id).HasMaxLength(42);
        s.Property(x => x.StoreId).HasMaxLength(38).IsRequired();
        s.Property(x => x.SignerName).HasMaxLength(120).IsRequired();
        s.Property(x => x.SignerTitle).HasMaxLength(120).IsRequired();
        s.Property(x => x.ImagePng).IsRequired();
        s.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
        s.Property(x => x.SignedByUserId).HasMaxLength(100).IsRequired();
        s.HasIndex(x => new { x.StoreId, x.SignedAtUtc });
        s.HasOne<Store>().WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Cascade);
    }
}
