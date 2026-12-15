using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Configurations;

public sealed class StockLotConfiguration : IEntityTypeConfiguration<StockLot>
{
    public void Configure(EntityTypeBuilder<StockLot> builder)
    {
        builder.Property(l => l.LotNumber).HasMaxLength(StockLot.LotNumberMaxLength);

        // One lot per item, number and expiry, a lot with no expiry included.
        builder.HasIndex(l => new { l.ItemId, l.LotNumber, l.ExpiryDate }).IsUnique().AreNullsDistinct(false);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(l => l.SupplierId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StockLevelConfiguration : IEntityTypeConfiguration<StockLevel>
{
    public void Configure(EntityTypeBuilder<StockLevel> builder)
    {
        builder.Property(l => l.Sublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.HasIndex(l => new { l.ItemId, l.LotId, l.LocationId, l.Sublocation }).IsUnique();
        builder.HasIndex(l => l.LocationId);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockLot>().WithMany().HasForeignKey(l => l.LotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(table => table.HasCheckConstraint("CK_StockLevels_Quantity", "quantity >= 0"));
    }
}

public sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.FromSublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.Property(m => m.ToSublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.Property(m => m.FormType).HasMaxLength(StockMovement.FormTypeMaxLength);
        builder.Property(m => m.FormNumber).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.Property(m => m.Remarks).HasMaxLength(StockMovement.RemarksMaxLength);
        builder.HasIndex(m => new { m.ItemId, m.OccurredAt });
        builder.HasOne<Item>().WithMany().HasForeignKey(m => m.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockLot>().WithMany().HasForeignKey(m => m.LotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(m => m.FromLocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(m => m.ToLocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(m => m.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_StockMovements_Quantity", "quantity > 0");
            table.HasCheckConstraint("CK_StockMovements_Places", "from_location_id IS NOT NULL OR to_location_id IS NOT NULL");
        });
    }
}

public sealed class ReceiptConfiguration : IEntityTypeConfiguration<Receipt>
{
    public void Configure(EntityTypeBuilder<Receipt> builder)
    {
        builder.Property(r => r.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Reference).HasMaxLength(Receipt.ReferenceMaxLength);
        builder.Property(r => r.Remarks).HasMaxLength(Receipt.RemarksMaxLength);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(r => r.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(r => r.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.PostedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.VoidedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.ReceiptId).OnDelete(DeleteBehavior.Cascade);
        builder.ToTable(table => table.HasCheckConstraint("CK_Receipts_Number", "(status = 'Draft') = (number IS NULL)"));
    }
}

public sealed class ReceiptLineConfiguration : IEntityTypeConfiguration<ReceiptLine>
{
    public void Configure(EntityTypeBuilder<ReceiptLine> builder)
    {
        builder.Property(l => l.UomFactor).HasPrecision(18, ItemConfiguration.FactorScale);
        builder.Property(l => l.LotNumber).HasMaxLength(StockLot.LotNumberMaxLength);
        builder.Property(l => l.Sublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.Property(l => l.Temperature).HasPrecision(5, 1);
        builder.Property(l => l.RejectReason).HasMaxLength(ReceiptLine.RejectReasonMaxLength);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(l => l.UnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockLot>().WithMany().HasForeignKey(l => l.LotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrderLine>().WithMany().HasForeignKey(l => l.PurchaseOrderLineId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable("receipt_lines", table => table.HasCheckConstraint("CK_ReceiptLines_Quantity", "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0"));
    }
}
