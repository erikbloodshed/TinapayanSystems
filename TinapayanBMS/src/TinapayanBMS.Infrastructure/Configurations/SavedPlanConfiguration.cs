using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>
/// A saved plan's Version is PostgreSQL's xmin, so a save over another PC's is refused (ISavedPlanRepository.SaveAsync).
/// </summary>
public sealed class SavedPlanConfiguration : IEntityTypeConfiguration<SavedPlan>
{
    public void Configure(EntityTypeBuilder<SavedPlan> builder)
    {
        builder.Property(p => p.Name).HasMaxLength(SavedPlan.NameMaxLength).IsRequired();
        builder.Property(p => p.Version).IsRowVersion();

        builder.HasMany(p => p.Lines).WithOne().HasForeignKey(l => l.SavedPlanId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(p => p.ScheduleNumber).HasMaxLength(20);
        builder.HasIndex(p => p.ScheduleNumber).IsUnique();
        builder.Property(p => p.PreparedBy).HasMaxLength(ProductionOrder.NameMaxLength);
        builder.Property(p => p.ApprovedBy).HasMaxLength(ProductionOrder.NameMaxLength);
        builder.HasMany(p => p.Orders).WithOne().HasForeignKey(o => o.SavedPlanId).OnDelete(DeleteBehavior.Cascade);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_saved_plans_revision", "revision >= 0");
            // Approved by someone, at a time, or neither.
            t.HasCheckConstraint("ck_saved_plans_approved", "(approved_by IS NULL) = (approved_at IS NULL)");
        });
    }
}
