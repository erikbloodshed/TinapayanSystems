using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

public sealed class SavedPlanLineConfiguration : IEntityTypeConfiguration<SavedPlanLine>
{
    public void Configure(EntityTypeBuilder<SavedPlanLine> builder)
    {
        builder.Property(l => l.ProductName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.HasIndex(l => new { l.SavedPlanId, l.SortOrder }).IsUnique();
        builder.Property(l => l.Shift).HasMaxLength(40);
        builder.Property(l => l.LineOrOven).HasMaxLength(40);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_saved_plan_lines_units", "units > 0");
            t.HasCheckConstraint("ck_saved_plan_lines_made_units", "made_units IS NULL OR made_units >= 0");
            t.HasCheckConstraint(
                "ck_saved_plan_lines_leftover_units",
                "leftover_units IS NULL OR (made_units IS NOT NULL AND leftover_units >= 0 AND leftover_units <= made_units)");
        });
    }
}
