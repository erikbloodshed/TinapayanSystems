using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

public sealed class SavedBatchConfiguration : IEntityTypeConfiguration<SavedBatch>
{
    public void Configure(EntityTypeBuilder<SavedBatch> builder)
    {
        builder.Property(b => b.Name).HasMaxLength(SavedBatch.NameMaxLength).IsRequired();
        builder.Property(b => b.MixName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(b => b.Version).IsRowVersion();
        builder.HasIndex(b => b.Name).IsUnique();
        builder.HasMany(b => b.Members).WithOne().HasForeignKey(m => m.SavedBatchId).OnDelete(DeleteBehavior.Cascade);
        builder.ToTable(t => t.HasCheckConstraint("ck_saved_batches_multiplier", "multiplier > 0"));
    }
}
