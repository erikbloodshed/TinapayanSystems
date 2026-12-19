using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Configurations;

public sealed class RequisitionConfiguration : IEntityTypeConfiguration<Requisition>
{
    public void Configure(EntityTypeBuilder<Requisition> builder)
    {
        builder.ToTable("requisitions");
        builder.HasIndex(r => r.SourceId).IsUnique();
        builder.Property(r => r.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(r => r.Status);
        builder.Property(r => r.Remarks).HasMaxLength(Requisition.RemarksMaxLength);
        builder.Property(r => r.Reason).HasMaxLength(Requisition.ReasonMaxLength);
        builder.Property(r => r.SlipNumber).HasMaxLength(Requisition.SlipNumberMaxLength);
        builder.HasOne<Department>().WithMany().HasForeignKey(r => r.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(r => r.IssueFromLocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.RequisitionId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class RequisitionLineConfiguration : IEntityTypeConfiguration<RequisitionLine>
{
    public void Configure(EntityTypeBuilder<RequisitionLine> builder)
    {
        builder.ToTable("requisition_lines", table => table.HasCheckConstraint(
            "CK_RequisitionLines_Quantities",
            "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0 AND released_standard_quantity >= 0"));
        builder.Property(l => l.UomFactor).HasPrecision(18, ItemConfiguration.FactorScale);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(l => l.UnitId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ReleaseConfiguration : IEntityTypeConfiguration<Release>
{
    public void Configure(EntityTypeBuilder<Release> builder)
    {
        builder.ToTable("releases");
        builder.Property(r => r.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.ReceivedBy).HasMaxLength(Release.ReceivedByMaxLength);
        builder.Property(r => r.Remarks).HasMaxLength(Release.RemarksMaxLength);
        builder.HasOne<Requisition>().WithMany().HasForeignKey(r => r.RequisitionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(r => r.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.PostedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.ReleaseId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ReleaseLineConfiguration : IEntityTypeConfiguration<ReleaseLine>
{
    public void Configure(EntityTypeBuilder<ReleaseLine> builder)
    {
        builder.ToTable("release_lines", table =>
        {
            table.HasCheckConstraint("CK_ReleaseLines_Quantity", "quantity > 0");

            // A non-stocked item's line (docs/adr/0047) takes no lot, from no shelf.
            table.HasCheckConstraint("CK_ReleaseLines_NoStock", "lot_id IS NOT NULL OR sublocation = ''");
        });
        builder.Property(l => l.Sublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.HasOne<RequisitionLine>().WithMany().HasForeignKey(l => l.RequisitionLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockLot>().WithMany().HasForeignKey(l => l.LotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StoresReturnConfiguration : IEntityTypeConfiguration<StoresReturn>
{
    public void Configure(EntityTypeBuilder<StoresReturn> builder)
    {
        builder.ToTable("stores_returns");
        builder.HasIndex(r => r.SourceId).IsUnique();
        builder.Property(r => r.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Remarks).HasMaxLength(StoresReturn.RemarksMaxLength);
        builder.HasOne<Department>().WithMany().HasForeignKey(r => r.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.PostedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.StoresReturnId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class StoresReturnLineConfiguration : IEntityTypeConfiguration<StoresReturnLine>
{
    public void Configure(EntityTypeBuilder<StoresReturnLine> builder)
    {
        builder.ToTable("stores_return_lines", table => table.HasCheckConstraint("CK_StoresReturnLines_Quantity", "quantity > 0"));
        builder.Property(l => l.Sublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.HasOne<ReleaseLine>().WithMany().HasForeignKey(l => l.ReleaseLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockLot>().WithMany().HasForeignKey(l => l.LotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}
