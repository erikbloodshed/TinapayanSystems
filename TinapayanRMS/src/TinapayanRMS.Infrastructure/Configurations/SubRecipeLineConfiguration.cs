using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class SubRecipeLineConfiguration : IEntityTypeConfiguration<SubRecipeLine>
{
    public void Configure(EntityTypeBuilder<SubRecipeLine> builder)
    {
        // Backstop for SubRecipeRules.EnsureValidLines.
        builder.ToTable(t => t.HasCheckConstraint("CK_SubRecipeLines_Grams", "grams > 0"));

        // Deleting the sub-recipe takes its own lines with it.
        builder.HasOne(l => l.SubRecipe)
            .WithMany()
            .HasForeignKey(l => l.SubRecipeId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deleting an ingredient that's in use as a line is blocked instead.
        builder.HasOne(l => l.Ingredient)
            .WithMany()
            .HasForeignKey(l => l.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => new { l.SubRecipeId, l.IngredientId }).IsUnique();
    }
}
