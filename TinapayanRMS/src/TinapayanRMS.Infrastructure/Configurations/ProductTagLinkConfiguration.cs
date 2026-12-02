using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Configurations;

public sealed class ProductTagLinkConfiguration : IEntityTypeConfiguration<ProductTagLink>
{
    public void Configure(EntityTypeBuilder<ProductTagLink> builder)
    {
        // Deleting a product for good takes its tags off it; deleting a tag takes it off every product carrying it.
        builder.HasOne(l => l.Product)
            .WithMany()
            .HasForeignKey(l => l.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(l => l.Tag)
            .WithMany()
            .HasForeignKey(l => l.TagId)
            .OnDelete(DeleteBehavior.Cascade);

        // A product carries a tag once.
        builder.HasIndex(l => new { l.ProductId, l.TagId }).IsUnique();
    }
}
