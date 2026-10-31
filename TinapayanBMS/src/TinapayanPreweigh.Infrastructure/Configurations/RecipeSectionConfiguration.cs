using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

public sealed class RecipeSectionConfiguration : IEntityTypeConfiguration<RecipeSection>
{
    public void Configure(EntityTypeBuilder<RecipeSection> builder)
    {
        builder.Property(s => s.SectionName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(s => s.LinkedName).HasMaxLength(Pack.NameMaxLength);
        builder.Property(s => s.RoleName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(s => s.AuthoredField).HasMaxLength(20).IsRequired();

        builder.HasMany(s => s.Lines).WithOne().HasForeignKey(l => l.SectionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(s => new { s.ProductId, s.SortOrder }).IsUnique();
    }
}
