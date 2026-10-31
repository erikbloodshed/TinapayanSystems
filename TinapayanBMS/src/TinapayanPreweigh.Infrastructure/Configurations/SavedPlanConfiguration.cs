using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Configurations;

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
    }
}
