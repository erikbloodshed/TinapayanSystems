using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>A Batch Sheet: its number unique, its schedule's deletion refused while it has any (a schedule is revised, not deleted).</summary>
public sealed class BatchSheetConfiguration : IEntityTypeConfiguration<BatchSheet>
{
    public void Configure(EntityTypeBuilder<BatchSheet> builder)
    {
        builder.Property(s => s.Number).HasMaxLength(BatchSheet.NumberMaxLength).IsRequired();
        builder.HasIndex(s => s.Number).IsUnique();
        builder.Property(s => s.MixName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(s => s.ForText).HasMaxLength(BatchSheet.TextMaxLength).IsRequired();
        builder.Property(s => s.OrdersServed).HasMaxLength(BatchSheet.TextMaxLength).IsRequired();
        builder.HasOne<SavedPlan>().WithMany().HasForeignKey(s => s.SavedPlanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.SavedPlanId);
        builder.ToTable(t => t.HasCheckConstraint("ck_batch_sheets_batch", "batch_number >= 1 AND batch_number <= batch_count"));
    }
}
