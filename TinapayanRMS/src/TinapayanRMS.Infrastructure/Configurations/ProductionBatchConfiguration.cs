using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class ProductionBatchConfiguration : IEntityTypeConfiguration<ProductionBatch>
{
    public void Configure(EntityTypeBuilder<ProductionBatch> builder)
    {
        // Backstop for ProductionBatchRules.EnsureValid.
        builder.ToTable(t => t.HasCheckConstraint("CK_ProductionBatches_Multiplier", "multiplier > 0"));

        builder.Property(b => b.Name).HasMaxLength(ProductionBatchRules.NameMaxLength).IsRequired();
        builder.HasIndex(b => b.Name).IsUnique();

        // A product's own sub-recipe taken out of its recipe is deleted by its Save (SetRecipeAsync), and its batches with it,
        // rather than the Save refused. Sub-Recipes' Delete is refused first, naming the batches (SubRecipeRepository).
        builder.HasOne(b => b.SubRecipe)
            .WithMany()
            .HasForeignKey(b => b.SubRecipeId)
            .OnDelete(DeleteBehavior.Cascade);

        // Each member names the batch and its sub-recipe together, so a member's sub-recipe is always its batch's, and the
        // unique indexes on the members hold a use to one batch of it. Deleting a batch takes its members with it.
        builder.HasAlternateKey(b => new { b.Id, b.SubRecipeId });
        builder.HasMany(b => b.Members)
            .WithOne(m => m.ProductionBatch)
            .HasForeignKey(m => new { m.ProductionBatchId, m.SubRecipeId })
            .HasPrincipalKey(b => new { b.Id, b.SubRecipeId })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
