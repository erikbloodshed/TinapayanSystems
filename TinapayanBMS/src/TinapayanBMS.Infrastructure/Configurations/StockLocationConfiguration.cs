using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>Where stock is kept: a name unique ignoring case; the pre-weigh department and one primary storage location seeded.</summary>
public sealed class StockLocationConfiguration : IEntityTypeConfiguration<StockLocation>
{
    public void Configure(EntityTypeBuilder<StockLocation> builder)
    {
        builder.Property(l => l.Name).HasMaxLength(StockLocation.NameMaxLength).IsRequired();
        builder.HasIndex(l => l.Name).IsUnique();
        builder.Property(l => l.Store).HasConversion<string>().HasMaxLength(20);
        builder.Property(l => l.Version).IsRowVersion();

        // SOP-PRD-001, section 1: one pre-weigh department, and primary storage "in several locations", the shop's to name.
        builder.HasData(
            new StockLocation { Id = StockLocation.PreWeighId, Name = "Pre-weigh", Store = StockStore.PreWeigh, IsActive = true },
            new StockLocation { Id = 2, Name = "Warehouse", Store = StockStore.Primary, IsActive = true });
    }
}
