using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using BatchFlow.Domain.Entities;

namespace BatchFlow.Infrastructure.Configurations;

/// <summary>Each made ingredient's lines in their order: planning scales them in it (ScaleBom).</summary>
public sealed class RecipeBomLineConfiguration : IEntityTypeConfiguration<RecipeBomLine>
{
    public void Configure(EntityTypeBuilder<RecipeBomLine> builder) =>
        builder.HasIndex(l => new { l.IngredientId, l.SortOrder }).IsUnique();
}
