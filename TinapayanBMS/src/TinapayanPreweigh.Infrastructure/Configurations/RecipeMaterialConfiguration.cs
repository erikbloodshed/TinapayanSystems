using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

public sealed class RecipeMaterialConfiguration : IEntityTypeConfiguration<RecipeMaterial>
{
    public void Configure(EntityTypeBuilder<RecipeMaterial> builder)
    {
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Name).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(m => m.Type).HasMaxLength(20).IsRequired();
        builder.Property(m => m.Unit).HasMaxLength(20).IsRequired();
        builder.Property(m => m.BuyUnit).HasMaxLength(Pack.NameMaxLength);
    }
}
