using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class SubRecipePackagingLineConfiguration : IEntityTypeConfiguration<SubRecipePackagingLine>
{
    public void Configure(EntityTypeBuilder<SubRecipePackagingLine> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("CK_SubRecipePackagingLines_QtyPerSet", "qty_per_set > 0"));

        // Deleting the set takes its own lines with it.
        builder.HasOne(l => l.SubRecipe)
            .WithMany()
            .HasForeignKey(l => l.SubRecipeId)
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

        builder.HasIndex(l => new { l.SubRecipeId, l.PackagingMaterialId }).IsUnique();
    }
}
