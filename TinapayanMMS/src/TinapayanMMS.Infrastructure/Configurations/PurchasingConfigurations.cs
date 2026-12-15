using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Configurations;

public sealed class PurchaseOrderConfiguration : IEntityTypeConfiguration<PurchaseOrder>
{
    public void Configure(EntityTypeBuilder<PurchaseOrder> builder)
    {
        builder.Property(o => o.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(o => o.Number).IsUnique();
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(o => o.Status);
        builder.Property(o => o.Remarks).HasMaxLength(PurchaseOrder.RemarksMaxLength);
        builder.Property(o => o.Reason).HasMaxLength(PurchaseOrder.ReasonMaxLength);
        builder.Property(o => o.SupplierReference).HasMaxLength(PurchaseOrder.SupplierReferenceMaxLength);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(o => o.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(o => o.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TaxingScheme>().WithMany().HasForeignKey(o => o.TaxingSchemeId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(o => o.TaxName).HasMaxLength(PurchaseOrder.TaxNameMaxLength);
        builder.HasOne<User>().WithMany().HasForeignKey(o => o.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.ToTable(table => table.HasCheckConstraint("CK_PurchaseOrders_TaxRate", "tax_rate BETWEEN 0 AND 100"));
    }
}

public sealed class PurchaseOrderLineConfiguration : IEntityTypeConfiguration<PurchaseOrderLine>
{
    public void Configure(EntityTypeBuilder<PurchaseOrderLine> builder)
    {
        builder.Property(l => l.UomFactor).HasPrecision(18, ItemConfiguration.FactorScale);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(l => l.UnitId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable("purchase_order_lines", table =>
        {
            table.HasCheckConstraint(
                "CK_PurchaseOrderLines_Quantities", "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0 AND unit_price >= 0 AND received_standard_quantity >= 0");
            table.HasCheckConstraint("CK_PurchaseOrderLines_Returned", "returned_standard_quantity >= 0 AND returned_standard_quantity <= received_standard_quantity");
            table.HasCheckConstraint(
                "CK_PurchaseOrderLines_Discount", "discount >= 0 AND (CASE WHEN is_discount_percent THEN discount <= 100 ELSE discount <= unit_price END)");
        });
    }
}

public sealed class SupplierReturnConfiguration : IEntityTypeConfiguration<SupplierReturn>
{
    public void Configure(EntityTypeBuilder<SupplierReturn> builder)
    {
        builder.Property(r => r.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Reason).HasMaxLength(SupplierReturn.ReasonMaxLength);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(r => r.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(r => r.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.PostedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.VoidedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.SupplierReturnId).OnDelete(DeleteBehavior.Cascade);
        builder.ToTable(table => table.HasCheckConstraint("CK_SupplierReturns_Number", "(status = 'Draft') = (number IS NULL)"));
    }
}

public sealed class SupplierReturnLineConfiguration : IEntityTypeConfiguration<SupplierReturnLine>
{
    public void Configure(EntityTypeBuilder<SupplierReturnLine> builder)
    {
        builder.Property(l => l.Sublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.Property(l => l.Reason).HasMaxLength(SupplierReturn.ReasonMaxLength);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockLot>().WithMany().HasForeignKey(l => l.LotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ReceiptLine>().WithMany().HasForeignKey(l => l.ReceiptLineId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable("supplier_return_lines", table => table.HasCheckConstraint("CK_SupplierReturnLines_Quantity", "quantity > 0"));
    }
}
