using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class ProductSubRecipeUsageConfiguration : IEntityTypeConfiguration<ProductSubRecipeUsage>
{
    public void Configure(EntityTypeBuilder<ProductSubRecipeUsage> builder)
    {
        // Deleting the product takes its own usages with it.
        builder.HasOne(u => u.Product)
            .WithMany()
            .HasForeignKey(u => u.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deleting a sub-recipe that another product still uses is blocked instead.
        builder.HasOne(u => u.SubRecipe)
            .WithMany()
            .HasForeignKey(u => u.SubRecipeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(u => new { u.ProductId, u.SubRecipeId }).IsUnique();

        // 0 means "not sized yet": a section goes into the recipe before how much of it a piece takes is
        // known (ProductRules.EnsureValidUsages). Only a negative piece size is refused.
        builder.ToTable(t => t.HasCheckConstraint("CK_ProductSubRecipeUsages_AuthoredValue", "authored_value >= 0"));
    }
}
