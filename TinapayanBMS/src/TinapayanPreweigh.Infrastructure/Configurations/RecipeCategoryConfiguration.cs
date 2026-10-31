using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

/// <summary>
/// The copy from TinapayanRMS is keyed by RMS's own ids (never generated here), and its names are as long as a pack's,
/// twice what RMS allows. It has no foreign keys out of it: nothing else here points at a copied row.
/// </summary>
public sealed class RecipeCategoryConfiguration : IEntityTypeConfiguration<RecipeCategory>
{
    public void Configure(EntityTypeBuilder<RecipeCategory> builder)
    {
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(c => c.Type).HasMaxLength(20).IsRequired();
    }
}
