using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Configurations;

/// <summary>The product categories: the name unique ignoring case, which the products hold theirs by.</summary>
public sealed class ProductCategoryConfiguration : IEntityTypeConfiguration<ProductCategory>
{
    public void Configure(EntityTypeBuilder<ProductCategory> builder)
    {
        builder.Property(c => c.Name).HasMaxLength(ProductCategory.NameMaxLength).IsRequired();
        builder.Property(c => c.CodeFormat).HasMaxLength(ProductCategory.CodeFormatMaxLength);
        builder.HasIndex(c => c.Name).IsUnique();
    }
}
