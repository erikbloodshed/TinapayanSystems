using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class SubRecipeConfiguration : IEntityTypeConfiguration<SubRecipe>
{
    public void Configure(EntityTypeBuilder<SubRecipe> builder)
    {
        // Products pick sub-recipes by name, so every one has a name no other has.
        builder.Property(s => s.Name).HasMaxLength(100).IsRequired();
        builder.Property(s => s.SectionName).HasMaxLength(100);
        builder.HasIndex(s => s.Name).IsUnique();

        // Restrict, not Cascade: this is also how "a role can't be deleted while any
        // sub-recipe uses it" (PLAN.md's SubRecipeRole rule) is enforced — no
        // separate application-level check needed.
        builder.HasOne(s => s.Role)
            .WithMany()
            .HasForeignKey(s => s.RoleId)
            .OnDelete(DeleteBehavior.Restrict);

        // Deleting a product takes its own sub-recipes (and their lines) with it. Nothing but the owner uses one: other
        // products can copy it, not link it. One on the Sub-Recipes screen has no owner.
        builder.HasOne(s => s.OwnerProduct)
            .WithMany()
            .HasForeignKey(s => s.OwnerProductId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
