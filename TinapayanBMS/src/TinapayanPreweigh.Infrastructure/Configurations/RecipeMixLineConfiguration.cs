using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

public sealed class RecipeMixLineConfiguration : IEntityTypeConfiguration<RecipeMixLine>
{
    public void Configure(EntityTypeBuilder<RecipeMixLine> builder)
    {
        builder.Property(l => l.IngredientName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.HasIndex(l => new { l.MixId, l.SortOrder }).IsUnique();
    }
}
