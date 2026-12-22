using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Configurations;

public sealed class ItemConfiguration : IEntityTypeConfiguration<Item>
{
    /// <summary>A unit's factor keeps 6 decimals (docs/adr/0021), a quantity 4.</summary>
    public const int FactorScale = 6;

    public void Configure(EntityTypeBuilder<Item> builder)
    {
        builder.Property(i => i.Name).HasMaxLength(Item.NameMaxLength);
        builder.HasIndex(i => i.Name).IsUnique();
        builder.Property(i => i.Description).HasMaxLength(Item.DescriptionMaxLength);
        builder.Property(i => i.Remarks).HasMaxLength(Item.RemarksMaxLength);
        builder.Property(i => i.DefaultSublocation).HasMaxLength(Sublocation.NameMaxLength);

        // By name; what was there before it is stocked (docs/adr/0047).
        builder.Property(i => i.InventoryType).HasConversion<string>().HasMaxLength(20)
            .HasDefaultValue(TinapayanMMS.Domain.Enums.InventoryType.Stocked).ValueGeneratedNever();
        builder.Property(i => i.PurchasingFactor).HasPrecision(18, FactorScale);
        builder.Property(i => i.IssuingFactor).HasPrecision(18, FactorScale);
        builder.HasIndex(i => i.RmsMaterialId).IsUnique();
        builder.ComplexProperty(i => i.Measurements, measured =>
        {
            measured.Property(m => m.NetWeight).HasColumnName("net_weight");
            measured.Property(m => m.NetWeightUnit).HasColumnName("net_weight_unit");
            measured.Property(m => m.Length).HasColumnName("length");
            measured.Property(m => m.LengthUnit).HasColumnName("length_unit");
            measured.Property(m => m.Width).HasColumnName("width");
            measured.Property(m => m.WidthUnit).HasColumnName("width_unit");
            measured.Property(m => m.Height).HasColumnName("height");
            measured.Property(m => m.HeightUnit).HasColumnName("height_unit");
        });

        // What an item refers to can't be deleted while it does.
        builder.HasOne<ItemCategory>().WithMany().HasForeignKey(i => i.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(i => i.StandardUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(i => i.PurchasingUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(i => i.IssuingUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(i => i.PreferredSupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(i => i.LastSupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(i => i.DefaultLocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(i => i.Suppliers).WithOne().HasForeignKey(s => s.ItemId).OnDelete(DeleteBehavior.Cascade);

        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_Items_PurchasingFactor", "(purchasing_unit_id IS NULL) = (purchasing_factor IS NULL) AND (purchasing_factor IS NULL OR purchasing_factor > 0)");
            table.HasCheckConstraint("CK_Items_IssuingFactor", "(issuing_unit_id IS NULL) = (issuing_factor IS NULL) AND (issuing_factor IS NULL OR issuing_factor > 0)");
            table.HasCheckConstraint("CK_Items_Measurements", "(net_weight IS NULL OR net_weight > 0) AND (length IS NULL OR length > 0) AND (width IS NULL OR width > 0) AND (height IS NULL OR height > 0)");
            table.HasCheckConstraint("CK_Items_Reorder", "(reorder_point IS NULL OR reorder_point >= 0) AND (reorder_quantity IS NULL OR reorder_quantity >= 0)");
        });
    }
}

public sealed class SupplierItemConfiguration : IEntityTypeConfiguration<SupplierItem>
{
    public void Configure(EntityTypeBuilder<SupplierItem> builder)
    {
        builder.ToTable("supplier_items", table => table.HasCheckConstraint("CK_SupplierItems_Pack", "(pack_unit_id IS NULL) = (pack_factor IS NULL) AND (pack_factor IS NULL OR pack_factor > 0)"));
        builder.HasIndex(s => new { s.SupplierId, s.ItemId }).IsUnique();
        builder.Property(s => s.SupplierCode).HasMaxLength(SupplierItem.SupplierCodeMaxLength);
        builder.Property(s => s.VatType).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.PackFactor).HasPrecision(18, ItemConfiguration.FactorScale);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(s => s.SupplierId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(s => s.PackUnitId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ItemUnitChangeConfiguration : IEntityTypeConfiguration<ItemUnitChange>
{
    public void Configure(EntityTypeBuilder<ItemUnitChange> builder)
    {
        builder.ToTable("item_unit_changes", table => table.HasCheckConstraint("CK_ItemUnitChanges_PerOld", "per_old > 0"));
        builder.Property(c => c.PerOld).HasPrecision(18, ItemConfiguration.FactorScale);
        builder.HasIndex(c => new { c.ItemId, c.ChangedAt });
        builder.HasOne<Item>().WithMany().HasForeignKey(c => c.ItemId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(c => c.FromUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(c => c.ToUnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
