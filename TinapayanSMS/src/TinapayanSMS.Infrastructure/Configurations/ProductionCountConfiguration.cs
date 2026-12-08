using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Configurations;

/// <summary>What's been made for a day's orders: one for each day, product and unit; a product with any stays.</summary>
public sealed class ProductionCountConfiguration : IEntityTypeConfiguration<ProductionCount>
{
    public void Configure(EntityTypeBuilder<ProductionCount> builder)
    {
        builder.Property(c => c.Unit).HasMaxLength(Product.UnitMaxLength).IsRequired();
        builder.Property(c => c.Version).IsRowVersion();
        builder.HasIndex(c => new { c.Day, c.ProductId, c.Unit }).IsUnique();
        builder.HasOne(c => c.Product).WithMany().HasForeignKey(c => c.ProductId).OnDelete(DeleteBehavior.Restrict);
    }
}
