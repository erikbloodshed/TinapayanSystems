using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Configurations;

public sealed class StockAdjustmentConfiguration : IEntityTypeConfiguration<StockAdjustment>
{
    public void Configure(EntityTypeBuilder<StockAdjustment> builder)
    {
        builder.ToTable("stock_adjustments");
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(a => a.Number).IsUnique();
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(a => a.Status);
        builder.Property(a => a.Remarks).HasMaxLength(StockAdjustment.RemarksMaxLength);
        builder.Property(a => a.Reason).HasMaxLength(StockAdjustment.ReasonMaxLength);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.PostedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(a => a.Lines).WithOne().HasForeignKey(l => l.StockAdjustmentId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class StockAdjustmentLineConfiguration : IEntityTypeConfiguration<StockAdjustmentLine>
{
    public void Configure(EntityTypeBuilder<StockAdjustmentLine> builder)
    {
        builder.ToTable("stock_adjustment_lines", table => table.HasCheckConstraint("CK_StockAdjustmentLines_Quantities", "before >= 0 AND change <> 0"));
        builder.Property(l => l.Sublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.Property(l => l.WastageReason).HasConversion<string>().HasMaxLength(20);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class CountSheetConfiguration : IEntityTypeConfiguration<CountSheet>
{
    public void Configure(EntityTypeBuilder<CountSheet> builder)
    {
        builder.ToTable("count_sheets");
        builder.Property(c => c.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(c => c.Number).IsUnique();
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Remarks).HasMaxLength(CountSheet.RemarksMaxLength);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.CompletedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(c => c.Lines).WithOne().HasForeignKey(l => l.CountSheetId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class CountSheetLineConfiguration : IEntityTypeConfiguration<CountSheetLine>
{
    public void Configure(EntityTypeBuilder<CountSheetLine> builder)
    {
        builder.ToTable("count_sheet_lines", table =>
        {
            table.HasCheckConstraint("CK_CountSheetLines_Quantities", "(snapshot IS NULL OR snapshot >= 0) AND (counted IS NULL OR counted >= 0)");

            // The unit it's counted in (docs/adr/0060): with its factor, and the packs and the loose only with it, Counted there when either is.
            table.HasCheckConstraint("CK_CountSheetLines_Unit", "(unit_id IS NULL) = (uom_factor IS NULL) AND (uom_factor IS NULL OR uom_factor > 0) AND (packs IS NULL OR packs >= 0) AND (loose IS NULL OR loose >= 0) AND (CASE WHEN unit_id IS NULL THEN packs IS NULL AND loose IS NULL ELSE (counted IS NULL) = (packs IS NULL AND loose IS NULL) END)");
        });
        builder.Property(l => l.UomFactor).HasPrecision(18, ItemConfiguration.FactorScale);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(l => l.UnitId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(l => l.Sublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StockTransferConfiguration : IEntityTypeConfiguration<StockTransfer>
{
    public void Configure(EntityTypeBuilder<StockTransfer> builder)
    {
        builder.ToTable("stock_transfers");
        builder.Property(t => t.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(t => t.Number).IsUnique();
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Remarks).HasMaxLength(StockTransfer.RemarksMaxLength);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.PostedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(t => t.Lines).WithOne().HasForeignKey(l => l.StockTransferId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class StockTransferLineConfiguration : IEntityTypeConfiguration<StockTransferLine>
{
    public void Configure(EntityTypeBuilder<StockTransferLine> builder)
    {
        builder.ToTable("stock_transfer_lines", table => table.HasCheckConstraint("CK_StockTransferLines_Quantity", "quantity > 0"));
        builder.Property(l => l.FromSublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.Property(l => l.ToSublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.FromLocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.ToLocationId).OnDelete(DeleteBehavior.Restrict);
    }
}
