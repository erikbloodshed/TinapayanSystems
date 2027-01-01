using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Configurations;

public sealed class StockLevelConfiguration : IEntityTypeConfiguration<StockLevel>
{
    public void Configure(EntityTypeBuilder<StockLevel> builder)
    {
        builder.Property(l => l.Sublocation).HasMaxLength(Sublocation.NameMaxLength);
        // One level an item a place: stock is kept by place, with no lots (docs/adr/0049).
        builder.HasIndex(l => new { l.ItemId, l.LocationId, l.Sublocation }).IsUnique();
        builder.HasIndex(l => l.LocationId);
        builder.HasOne<Item>().WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId).OnDelete(DeleteBehavior.Restrict);

        // No check that the quantity is 0 or above: the business can allow negative stock at any time (Settings → Stock and
        // Purchasing, docs/adr/0022), so the floor is StockPoster's, the only writer of a level, and not the table's.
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
