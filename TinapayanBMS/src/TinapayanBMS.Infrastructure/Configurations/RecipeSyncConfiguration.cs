using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>One row only, the last sync's.</summary>
public sealed class RecipeSyncConfiguration : IEntityTypeConfiguration<RecipeSync>
{
    public void Configure(EntityTypeBuilder<RecipeSync> builder)
    {
        builder.ToTable("recipe_sync", t => t.HasCheckConstraint("ck_recipe_sync_one_row", $"id = {RecipeSync.OnlyId}"));
        builder.Property(s => s.Id).ValueGeneratedNever();
    }
}
