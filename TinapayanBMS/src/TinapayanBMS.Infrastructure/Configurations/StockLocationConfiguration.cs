using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>Where these cards' stock is kept: the pre-weigh department, seeded, and no other (SOP-PRD-001, section 1).</summary>
public sealed class StockLocationConfiguration : IEntityTypeConfiguration<StockLocation>
{
    public void Configure(EntityTypeBuilder<StockLocation> builder)
    {
        builder.Property(l => l.Name).HasMaxLength(StockLocation.NameMaxLength).IsRequired();
        builder.HasIndex(l => l.Name).IsUnique();
        builder.HasData(new StockLocation { Id = StockLocation.PreWeighId, Name = "Pre-weigh" });
    }
}
