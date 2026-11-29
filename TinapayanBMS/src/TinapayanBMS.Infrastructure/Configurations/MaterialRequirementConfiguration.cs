using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>The Material Requirements: a unique MRQ number, one a schedule's revision, kept with the schedule.</summary>
public sealed class MaterialRequirementConfiguration : IEntityTypeConfiguration<MaterialRequirement>
{
    public void Configure(EntityTypeBuilder<MaterialRequirement> builder)
    {
        builder.Property(r => r.Number).HasMaxLength(MaterialRequirement.NumberMaxLength).IsRequired();
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.ScheduleNumber).HasMaxLength(MaterialRequirement.NumberMaxLength).IsRequired();
        builder.HasIndex(r => new { r.SavedPlanId, r.ScheduleRevision }).IsUnique();
        builder.Property(r => r.ComputedBy).HasMaxLength(StaffMember.NameMaxLength).IsRequired();
        builder.Property(r => r.PreWeighCountedBy).HasMaxLength(StaffMember.NameMaxLength);
        builder.Property(r => r.PrimaryCountedBy).HasMaxLength(StaffMember.NameMaxLength);
        builder.Property(r => r.Version).IsRowVersion();
        builder.HasOne<SavedPlan>().WithMany().HasForeignKey(r => r.SavedPlanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.MaterialRequirementId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>A requirement's lines: grams needed above 0, counts not below 0.</summary>
public sealed class MaterialRequirementLineConfiguration : IEntityTypeConfiguration<MaterialRequirementLine>
{
    public void Configure(EntityTypeBuilder<MaterialRequirementLine> builder)
    {
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_material_requirement_lines_required", "required_grams > 0");
            t.HasCheckConstraint("ck_material_requirement_lines_counts", "(pre_weigh_counted IS NULL OR pre_weigh_counted >= 0) AND (primary_counted IS NULL OR primary_counted >= 0)");
        });
        builder.Property(l => l.MaterialName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.Kits).HasMaxLength(MaterialRequirementLine.KitsMaxLength).IsRequired();
        builder.Property(l => l.PurchaseNumber).HasMaxLength(Purchase.NumberMaxLength);
    }
}
