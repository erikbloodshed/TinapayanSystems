using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using BatchFlow.Domain.Entities;

namespace BatchFlow.Infrastructure.Configurations;

public sealed class RecipeProductComponentConfiguration : IEntityTypeConfiguration<RecipeProductComponent>
{
    public void Configure(EntityTypeBuilder<RecipeProductComponent> builder) =>
        builder.HasIndex(c => new { c.ProductId, c.SortOrder }).IsUnique();
}
