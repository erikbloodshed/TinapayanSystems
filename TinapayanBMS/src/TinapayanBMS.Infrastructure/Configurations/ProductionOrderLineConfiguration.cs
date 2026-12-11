using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

public sealed class ProductionOrderLineConfiguration : IEntityTypeConfiguration<ProductionOrderLine>
{
    public void Configure(EntityTypeBuilder<ProductionOrderLine> builder)
    {
        builder.Property(l => l.ProductName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.HasIndex(l => new { l.ProductionOrderId, l.SortOrder }).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("ck_production_order_lines_quantity", "quantity > 0"));
    }
}
