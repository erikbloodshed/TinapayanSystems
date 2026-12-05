using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class UsageSectionLineConfiguration : IEntityTypeConfiguration<UsageSectionLine>
{
    public void Configure(EntityTypeBuilder<UsageSectionLine> builder)
    {
        // Backstop for ProductRules.EnsureValidSectionLines.
        builder.ToTable(t => t.HasCheckConstraint("CK_UsageSectionLines_Grams", "grams > 0"));

        // Taking the section out of the recipe takes its lines with it, as it takes its add-ins: a Save deletes every usage
        // of the product before it writes them again (ProductSubRecipeUsageRepository.SetRecipeAsync).
        builder.HasOne(l => l.Usage)
            .WithMany()
            .HasForeignKey(l => l.UsageId)
            .OnDelete(DeleteBehavior.Cascade);

        // The section it uses is another of the same product's, whose usage (Restrict) keeps its sub-recipe from being
        // deleted from under it; a Save deletes the usages, and these with them, before any sub-recipe it drops. Only
        // deleting the product for good reaches this, deleting its own sub-recipes and its usages in one statement by
        // their cascades: Restrict, or no action, refused it there, checked before the usages' cascade had taken the lines.
        builder.HasOne<SubRecipe>()
            .WithMany()
            .HasForeignKey(l => l.SectionSubRecipeId)
            .OnDelete(DeleteBehavior.Cascade);

        // A kit in use can't be deleted (KitRepository.DeleteAsync says where it's used).
        builder.HasOne<Kit>()
            .WithMany()
            .HasForeignKey(l => l.KitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => new { l.UsageId, l.SectionSubRecipeId }).IsUnique();
    }
}
