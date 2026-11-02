using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

public sealed class RecipeProductPackagingConfiguration : IEntityTypeConfiguration<RecipeProductPackaging>
{
    public void Configure(EntityTypeBuilder<RecipeProductPackaging> builder)
    {
        builder.ToTable("recipe_product_packaging");
        builder.HasIndex(p => new { p.ProductId, p.SortOrder }).IsUnique();
    }
}
