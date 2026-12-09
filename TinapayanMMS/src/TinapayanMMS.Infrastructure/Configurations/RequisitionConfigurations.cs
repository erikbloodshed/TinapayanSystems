using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Configurations;

public sealed class RequisitionConfiguration : IEntityTypeConfiguration<Requisition>
{
    public void Configure(EntityTypeBuilder<Requisition> builder)
    {
        builder.ToTable("requisitions");
        builder.Property(r => r.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(r => r.Status);
        builder.Property(r => r.JobOrder).HasMaxLength(Requisition.JobOrderMaxLength);
        builder.HasIndex(r => r.JobOrder);
        builder.Property(r => r.Remarks).HasMaxLength(Requisition.RemarksMaxLength);
        builder.Property(r => r.Reason).HasMaxLength(Requisition.ReasonMaxLength);
        builder.HasOne<Location>().WithMany().HasForeignKey(r => r.IssueFromLocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ApprovedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.RequisitionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class RequisitionLineConfiguration : IEntityTypeConfiguration<RequisitionLine>
{
    public void Configure(EntityTypeBuilder<RequisitionLine> builder)
    {
        builder.ToTable("requisition_lines", table => table.HasCheckConstraint(
            "CK_RequisitionLines_Quantities",
            "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0 AND released_standard_quantity >= 0 AND (approved_quantity IS NULL OR (approved_quantity >= 0 AND approved_quantity <= quantity))"));
        builder.Property(l => l.UomFactor).HasPrecision(18, ItemConfiguration.FactorScale);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(l => l.UnitId).OnDelete(DeleteBehavior.Restrict);
    }
}
