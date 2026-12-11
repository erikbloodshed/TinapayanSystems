using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

public sealed class StandingOrderLineConfiguration : IEntityTypeConfiguration<StandingOrderLine>
{
    public void Configure(EntityTypeBuilder<StandingOrderLine> builder)
    {
        builder.Property(l => l.ProductName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.HasIndex(l => new { l.StandingOrderId, l.SortOrder }).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("ck_standing_order_lines_quantity", "quantity > 0"));
    }
}
