using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class RawMaterialBrandPriceConfiguration : IEntityTypeConfiguration<RawMaterialBrandPrice>
{
    public void Configure(EntityTypeBuilder<RawMaterialBrandPrice> builder)
    {
        builder.Property(p => p.Brand).HasMaxLength(RawMaterialBrandPriceValidator.MaxBrandLength);

        // A supplier can't be deleted while a price names it (SupplierRepository says which).
        builder.HasOne<Supplier>()
            .WithMany()
            .HasForeignKey(p => p.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.RawMaterial)
            .WithMany()
            .HasForeignKey(p => p.RawMaterialId)
            .OnDelete(DeleteBehavior.Cascade);

        // A unit of measure a pack is bought in, or its contents are typed in, can't be deleted while that price exists.
        builder.HasOne(p => p.PackUnit)
            .WithMany()
            .HasForeignKey(p => p.PackUnitId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(p => p.ContentsUnit)
            .WithMany()
            .HasForeignKey(p => p.ContentsUnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.RawMaterialId);

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_RawMaterialBrandPrices_Price", "price > 0");

            // A price is divided by what its pack holds (RawMaterialRules.CostPerBaseUnit), so a pack holds something.
            t.HasCheckConstraint("CK_RawMaterialBrandPrices_BaseUnitsPerPack", "base_units_per_pack > 0");
            t.HasCheckConstraint("CK_RawMaterialBrandPrices_ContentsQuantity", "contents_quantity > 0");
        });
    }
}
