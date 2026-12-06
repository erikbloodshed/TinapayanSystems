using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class ProductionBatchMemberConfiguration : IEntityTypeConfiguration<ProductionBatchMember>
{
    public void Configure(EntityTypeBuilder<ProductionBatchMember> builder)
    {
        // A product or a made ingredient, never both and never neither (ProductionBatchRules.EnsureValid).
        builder.ToTable(t => t.HasCheckConstraint("CK_ProductionBatchMembers_OneKind", "(product_id IS NULL) <> (made_ingredient_id IS NULL)"));

        // A batch only lays out what's mixed, so deleting what shares it isn't blocked: it's taken out instead.
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(m => m.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<RawMaterial>()
            .WithMany()
            .HasForeignKey(m => m.MadeIngredientId)
            .OnDelete(DeleteBehavior.Cascade);

        // A use of a sub-recipe is in one saved batch of it at most (nulls are distinct, so each index holds only its kind).
        builder.HasIndex(m => new { m.SubRecipeId, m.ProductId }).IsUnique();
        builder.HasIndex(m => new { m.SubRecipeId, m.MadeIngredientId }).IsUnique();
    }
}
