using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class RawMaterialPriceHistoryConfiguration : IEntityTypeConfiguration<RawMaterialPriceHistory>
{
    public void Configure(EntityTypeBuilder<RawMaterialPriceHistory> builder)
    {
        builder.Property(h => h.Brand).HasMaxLength(RawMaterialBrandPriceValidator.MaxBrandLength);

        // A supplier can't be deleted while a price entry names it: deleting it mustn't rewrite the history.
        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(h => h.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        // Old: the supplier as typed, which SuppliersUpgrade turns into SupplierId and clears.
        builder.Property(h => h.LegacySupplier).HasColumnName("supplier").HasMaxLength(RawMaterialBrandPriceValidator.MaxBrandLength);

        builder.HasOne(h => h.RawMaterial)
            .WithMany()
            .HasForeignKey(h => h.RawMaterialId)
            .OnDelete(DeleteBehavior.Cascade);

        // A unit of measure something was priced in can't be deleted while that price entry exists: deleting it mustn't
        // take the price history with it.
        builder.HasOne(h => h.PackUnit)
            .WithMany()
            .HasForeignKey(h => h.PackUnitId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(h => h.ContentsUnit)
            .WithMany()
            .HasForeignKey(h => h.ContentsUnitId)
            .OnDelete(DeleteBehavior.Restrict);

        // Old: the alternative unit an entry was for, which BrandPricePacksUpgrade moves into the pack and clears.
        builder.HasOne<RawMaterialUnit>()
            .WithMany()
            .HasForeignKey(h => h.UnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(h => new { h.RawMaterialId, h.Date });
    }
}
