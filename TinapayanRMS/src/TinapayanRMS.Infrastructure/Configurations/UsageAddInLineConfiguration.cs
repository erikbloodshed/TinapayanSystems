using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class UsageAddInLineConfiguration : IEntityTypeConfiguration<UsageAddInLine>
{
    public void Configure(EntityTypeBuilder<UsageAddInLine> builder)
    {
        // Backstop for AddInRules.EnsureValid.
        builder.ToTable(t => t.HasCheckConstraint("CK_UsageAddInLines_Grams", "grams > 0"));

        // Taking the sub-recipe out of the recipe takes this product's add-ins to it with it. The only
        // cascade path in is Products → ProductSubRecipeUsages → UsageAddInLines, a chain rather than a
        // second path: a usage's own sub-recipe FK is Restrict.
        builder.HasOne(l => l.Usage)
            .WithMany()
            .HasForeignKey(l => l.UsageId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deleting an ingredient that's in use as an add-in is blocked instead.
        builder.HasOne(l => l.Ingredient)
            .WithMany()
            .HasForeignKey(l => l.IngredientId)
            .OnDelete(DeleteBehavior.Restrict);

        // A kit in use can't be deleted (KitRepository.DeleteAsync says where it's used).
        builder.HasOne<Kit>()
            .WithMany()
            .HasForeignKey(l => l.KitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => new { l.UsageId, l.IngredientId }).IsUnique();
    }
}
