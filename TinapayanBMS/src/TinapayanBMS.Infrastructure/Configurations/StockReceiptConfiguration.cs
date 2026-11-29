using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>The receiving records: a unique RR number, kept with their lines.</summary>
public sealed class StockReceiptConfiguration : IEntityTypeConfiguration<StockReceipt>
{
    public void Configure(EntityTypeBuilder<StockReceipt> builder)
    {
        builder.Property(r => r.Number).HasMaxLength(StockReceipt.NumberMaxLength).IsRequired();
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.Supplier).HasMaxLength(StockReceipt.TextMaxLength).IsRequired();
        builder.Property(r => r.DeliveryReference).HasMaxLength(StockMovement.ReferenceMaxLength);
        builder.Property(r => r.ReceivedBy).HasMaxLength(StaffMember.NameMaxLength).IsRequired();
        builder.Property(r => r.Notes).HasMaxLength(StockMovement.TextMaxLength);
        builder.HasOne<StockLocation>().WithMany().HasForeignKey(r => r.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.StockReceiptId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Purchase>().WithMany().HasForeignKey(r => r.PurchaseId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(r => r.Lines).AutoInclude(false);
    }
}

/// <summary>A receiving record's lines: grams above 0.</summary>
public sealed class StockReceiptLineConfiguration : IEntityTypeConfiguration<StockReceiptLine>
{
    public void Configure(EntityTypeBuilder<StockReceiptLine> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("ck_stock_receipt_lines_quantity", "quantity > 0"));
        builder.Property(l => l.MaterialName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.Lot).HasMaxLength(StockMovement.LotMaxLength).IsRequired();
        builder.Property(l => l.RejectReason).HasMaxLength(StockMovement.TextMaxLength);
    }
}
