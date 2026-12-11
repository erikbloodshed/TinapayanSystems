using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>The Material Requisition &amp; Transfer slips: a unique MRS number, one a schedule's revision, an <c>xmin</c> version.</summary>
public sealed class MaterialRequisitionConfiguration : IEntityTypeConfiguration<MaterialRequisition>
{
    public void Configure(EntityTypeBuilder<MaterialRequisition> builder)
    {
        builder.Property(r => r.Number).HasMaxLength(MaterialRequisition.NumberMaxLength).IsRequired();
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.ScheduleNumber).HasMaxLength(MaterialRequisition.NumberMaxLength).IsRequired();
        builder.HasIndex(r => new { r.SavedPlanId, r.ScheduleRevision }).IsUnique();
        builder.Property(r => r.Shift).HasMaxLength(MaterialRequisition.ShiftMaxLength);
        builder.Property(r => r.SheetNumbers).HasMaxLength(MaterialRequisition.SheetsMaxLength).IsRequired();
        builder.Property(r => r.RequestedBy).HasMaxLength(StaffMember.NameMaxLength).IsRequired();
        builder.Property(r => r.ReleasedBy).HasMaxLength(StaffMember.NameMaxLength);
        builder.Property(r => r.CountedInBy).HasMaxLength(StaffMember.NameMaxLength);
        builder.Property(r => r.Version).IsRowVersion();
        builder.HasOne<SavedPlan>().WithMany().HasForeignKey(r => r.SavedPlanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.MaterialRequisitionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(r => r.Releases).WithOne().HasForeignKey(l => l.MaterialRequisitionId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>A slip's lines: what's needed, from pre-weigh and to transfer, none below 0.</summary>
public sealed class MaterialRequisitionLineConfiguration : IEntityTypeConfiguration<MaterialRequisitionLine>
{
    public void Configure(EntityTypeBuilder<MaterialRequisitionLine> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("ck_material_requisition_lines_grams", "needed_grams > 0 AND from_pre_weigh_grams >= 0 AND to_transfer_grams >= 0"));
        builder.Property(l => l.MaterialName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.Kits).HasMaxLength(MaterialRequirementLine.KitsMaxLength).IsRequired();
    }
}

/// <summary>A slip's released lots: grams released above 0, counted in between 0 and them.</summary>
public sealed class MaterialRequisitionReleaseConfiguration : IEntityTypeConfiguration<MaterialRequisitionRelease>
{
    public void Configure(EntityTypeBuilder<MaterialRequisitionRelease> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint(
            "ck_material_requisition_releases_grams", "released_grams > 0 AND (counted_in_grams IS NULL OR (counted_in_grams >= 0 AND counted_in_grams <= released_grams))"));
        builder.Property(l => l.MaterialName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.Lot).HasMaxLength(StockMovement.LotMaxLength).IsRequired();
        builder.Property(l => l.LocationName).HasMaxLength(StockLocation.NameMaxLength).IsRequired();
        builder.HasOne<StockLocation>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}
