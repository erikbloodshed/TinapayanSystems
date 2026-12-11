using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Configurations;

/// <summary>The products: the code and the name each unique ignoring case; the TinapayanRMS product indexed, for the API.</summary>
public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.Property(p => p.Code).HasMaxLength(Product.CodeMaxLength).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(Product.NameMaxLength).IsRequired();
        builder.Property(p => p.Category).HasMaxLength(Product.CategoryMaxLength);
        builder.Property(p => p.Unit).HasMaxLength(Product.UnitMaxLength).IsRequired();
        builder.Property(p => p.Price).HasPrecision(18, 4);
        builder.Property(p => p.Notes).HasMaxLength(Product.NotesMaxLength);
        builder.Property(p => p.Version).IsRowVersion();

        builder.HasIndex(p => p.Code).IsUnique();
        builder.HasIndex(p => p.Name).IsUnique();
        builder.HasIndex(p => p.RmsProductId);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_products_price", "price >= 0");
            t.HasCheckConstraint("ck_products_rms_product_id", "rms_product_id IS NULL OR rms_product_id > 0");
        });
    }
}
