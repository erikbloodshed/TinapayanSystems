using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class PackagingLineConfiguration : IEntityTypeConfiguration<PackagingLine>
{
    public void Configure(EntityTypeBuilder<PackagingLine> builder)
    {
        // Backstop for ProductRules.EnsureValidPackagingLines, on the figure that was typed (authored_field 0 is QtyPerUnit,
        // 1 UnitsPerPackagingUnit): reading a line divides by it. The other is worked out from it, and can round to 0 at this
        // column's 4 places, as 1 / 30,000 does, so it's left alone. Applies to the value as stored, after that rounding.
        builder.ToTable(t => t.HasCheckConstraint(
            "CK_PackagingLines_AuthoredQuantity",
            "(authored_field = 0 AND qty_per_unit > 0) OR (authored_field = 1 AND units_per_packaging_unit > 0)"));

        // Deleting the product takes its packaging lines with it.
        builder.HasOne(l => l.Product)
            .WithMany()
            .HasForeignKey(l => l.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deleting a packaging material that's in use by a product is blocked instead.
        builder.HasOne(l => l.PackagingMaterial)
            .WithMany()
            .HasForeignKey(l => l.PackagingMaterialId)
            .OnDelete(DeleteBehavior.Restrict);

        // A unit of measure can't be deleted while a line is entered in it: the key refuses it, which Failure words as in use.
        builder.HasOne(l => l.UnitOfMeasure)
            .WithMany()
            .HasForeignKey(l => l.UnitOfMeasureId)
            .OnDelete(DeleteBehavior.Restrict);

        // The retired alternative unit, kept until the shop has run PackagingLineUnitsUpgrade (the build plan's open items).
        builder.Property(l => l.LegacyUnitId).HasColumnName("unit_id");

        // One line per material per product, and per bulk pack: a material used twice by a unit belongs on a single line,
        // but tape can close each unit's bag and the bulk box too.
        builder.HasIndex(l => new { l.ProductId, l.PackagingMaterialId, l.IsBulk }).IsUnique();
    }
}
