using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

public sealed class SavedBatchMemberConfiguration : IEntityTypeConfiguration<SavedBatchMember>
{
    public void Configure(EntityTypeBuilder<SavedBatchMember> builder)
    {
        builder.Property(m => m.ProductName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        // A product is in one saved batch of a mix at most.
        builder.HasIndex(m => new { m.RmsSubAssemblyId, m.RmsProductId }).IsUnique();
    }
}
