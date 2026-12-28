using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Configurations;

public sealed class MaterialTransferConfiguration : IEntityTypeConfiguration<MaterialTransfer>
{
    public void Configure(EntityTypeBuilder<MaterialTransfer> builder)
    {
        builder.ToTable("material_transfers");
        builder.Property(t => t.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(t => t.Number).IsUnique();
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(t => t.Status);
        builder.Property(t => t.SlipNumber).HasMaxLength(MaterialTransfer.SlipNumberMaxLength);
        builder.Property(t => t.ReceivedBy).HasMaxLength(MaterialTransfer.ReceivedByMaxLength);
        builder.Property(t => t.Remarks).HasMaxLength(MaterialTransfer.RemarksMaxLength);
        builder.HasOne<Department>().WithMany().HasForeignKey(t => t.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(t => t.DepartmentId);
        builder.HasOne<Location>().WithMany().HasForeignKey(t => t.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(t => t.Lines).WithOne().HasForeignKey(l => l.MaterialTransferId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class IssuedLineConfiguration : IEntityTypeConfiguration<IssuedLine>
{
    public void Configure(EntityTypeBuilder<IssuedLine> builder)
    {
        builder.ToTable("issued_lines", table =>
        {
            table.HasCheckConstraint("CK_IssuedLines_Quantity", "quantity > 0 AND standard_quantity > 0 AND uom_factor > 0 AND settled_standard_quantity >= 0");

            // A non-stocked item's line (docs/adr/0047) takes nothing from any shelf.
            table.HasCheckConstraint("CK_IssuedLines_NoStock", "brings_stock OR sublocation = ''");
            table.HasCheckConstraint("CK_IssuedLines_Cost", "(settled_unit_cost IS NULL) = (settled_cost_factor IS NULL) AND (settled_unit_cost IS NULL OR settled_unit_cost >= 0 AND settled_cost_factor > 0)");
        });
        builder.Property(l => l.UomFactor).HasPrecision(18, ItemConfiguration.FactorScale);
        builder.Property(l => l.SettledUnitCost).HasPrecision(18, CostRules.Decimals);
        builder.Property(l => l.SettledCostFactor).HasPrecision(18, ItemConfiguration.FactorScale);
        builder.Property(l => l.Sublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.Property(l => l.SettledSublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.Property(l => l.BringsStock).HasDefaultValue(true).ValueGeneratedNever();
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.SettledItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(l => l.UnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.SettledLocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StockReturnConfiguration : IEntityTypeConfiguration<StockReturn>
{
    public void Configure(EntityTypeBuilder<StockReturn> builder)
    {
        builder.ToTable("stock_returns", table =>
            table.HasCheckConstraint(
                "CK_StockReturns_Party",
                "(direction = 'ToSupplier' AND supplier_id IS NOT NULL AND department_id IS NULL) OR (direction = 'ToStorage' AND department_id IS NOT NULL AND supplier_id IS NULL)"));
        builder.Property(r => r.Number).HasMaxLength(StockMovement.FormNumberMaxLength);
        builder.HasIndex(r => r.Number).IsUnique();
        builder.Property(r => r.Direction).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(r => r.Status);
        builder.Property(r => r.Reference).HasMaxLength(StockReturn.ReferenceMaxLength);
        builder.Property(r => r.Remarks).HasMaxLength(StockReturn.RemarksMaxLength);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(r => r.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(r => r.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.StockReturnId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class StockReturnLineConfiguration : IEntityTypeConfiguration<StockReturnLine>
{
    public void Configure(EntityTypeBuilder<StockReturnLine> builder)
    {
        builder.ToTable("stock_return_lines", table =>
        {
            table.HasCheckConstraint("CK_StockReturnLines_Quantity", "standard_quantity > 0 AND settled_standard_quantity >= 0");

            // Each line takes back one received line, or brings back one issued line.
            table.HasCheckConstraint("CK_StockReturnLines_Source", "(received_line_id IS NULL) <> (issued_line_id IS NULL)");
            table.HasCheckConstraint("CK_StockReturnLines_NoStock", "brings_stock OR sublocation = ''");
        });
        builder.Property(l => l.Sublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.Property(l => l.SettledSublocation).HasMaxLength(Sublocation.NameMaxLength);
        builder.Property(l => l.Reason).HasMaxLength(StockReturnLine.ReasonMaxLength);
        builder.Property(l => l.BringsStock).HasDefaultValue(true).ValueGeneratedNever();
        builder.HasOne<ReceivedLine>().WithMany().HasForeignKey(l => l.ReceivedLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(l => l.ReceivedLineId);
        builder.HasOne<IssuedLine>().WithMany().HasForeignKey(l => l.IssuedLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(l => l.IssuedLineId);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.SettledItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.SettledLocationId).OnDelete(DeleteBehavior.Restrict);
    }
}
