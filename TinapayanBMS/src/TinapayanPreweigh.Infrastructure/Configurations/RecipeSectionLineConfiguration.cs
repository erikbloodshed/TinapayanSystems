using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

public sealed class RecipeSectionLineConfiguration : IEntityTypeConfiguration<RecipeSectionLine>
{
    public void Configure(EntityTypeBuilder<RecipeSectionLine> builder)
    {
        builder.Property(l => l.IngredientName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.HasIndex(l => new { l.SectionId, l.IsAddIn, l.SortOrder }).IsUnique();
    }
}
