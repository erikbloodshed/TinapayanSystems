using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

public sealed class PackLineConfiguration : IEntityTypeConfiguration<PackLine>
{
    public void Configure(EntityTypeBuilder<PackLine> builder)
    {
        builder.Property(l => l.IngredientName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.ToTable(t => t.HasCheckConstraint("ck_pack_lines_grams", "grams > 0"));
    }
}
