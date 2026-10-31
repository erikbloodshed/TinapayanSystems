using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

public sealed class RecipeIngredientConfiguration : IEntityTypeConfiguration<RecipeIngredient>
{
    public void Configure(EntityTypeBuilder<RecipeIngredient> builder)
    {
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Name).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(i => i.CategoryName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(i => i.Source).HasMaxLength(20).IsRequired();
    }
}
