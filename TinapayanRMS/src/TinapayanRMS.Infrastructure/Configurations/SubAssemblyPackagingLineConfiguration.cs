using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class SubAssemblyPackagingLineConfiguration : IEntityTypeConfiguration<SubAssemblyPackagingLine>
{
    public void Configure(EntityTypeBuilder<SubAssemblyPackagingLine> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("CK_SubAssemblyPackagingLines_QtyPerSet", "qty_per_set > 0"));

        // Deleting the set takes its own lines with it.
        builder.HasOne(l => l.SubAssembly)
            .WithMany()
            .HasForeignKey(l => l.SubAssemblyId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deleting a packaging material that's in use by a set is blocked instead.
        builder.HasOne(l => l.PackagingMaterial)
            .WithMany()
            .HasForeignKey(l => l.PackagingMaterialId)
            .OnDelete(DeleteBehavior.Restrict);

        // The unit the quantity is entered in, when it isn't the material's base unit. A unit of measure a set line uses
        // can't be deleted: the key refuses it, which Failure words as in use.
        builder.HasOne(l => l.UnitOfMeasure)
            .WithMany()
            .HasForeignKey(l => l.UnitOfMeasureId)
            .OnDelete(DeleteBehavior.Restrict);

        // The retired alternative unit, kept until the shop has run PackagingLineUnitsUpgrade (the build plan's open items).
        builder.Property(l => l.LegacyUnitId).HasColumnName("unit_id");

        builder.HasIndex(l => new { l.SubAssemblyId, l.PackagingMaterialId }).IsUnique();
    }
}
