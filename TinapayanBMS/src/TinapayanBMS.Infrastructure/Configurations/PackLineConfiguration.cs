using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

public sealed class PackLineConfiguration : IEntityTypeConfiguration<PackLine>
{
    public void Configure(EntityTypeBuilder<PackLine> builder)
    {
        builder.Property(l => l.IngredientName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(l => l.Lot).HasMaxLength(Pack.NameMaxLength);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_pack_lines_grams", "grams > 0");
            t.HasCheckConstraint("ck_pack_lines_actual_grams", "actual_grams IS NULL OR actual_grams >= 0");
        });
    }
}
