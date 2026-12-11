using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>
/// The stock cards' lines: never 0 grams, a location kept while it has any, and indexed by material and location, which
/// is how a card is read.
/// </summary>
public sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("ck_stock_movements_quantity", "quantity <> 0"));
        builder.Property(m => m.MaterialName).HasMaxLength(200).IsRequired();
        builder.Property(m => m.Lot).HasMaxLength(StockMovement.LotMaxLength).IsRequired();
        builder.Property(m => m.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Reference).HasMaxLength(StockMovement.ReferenceMaxLength);
        builder.Property(m => m.Reason).HasMaxLength(StockMovement.TextMaxLength);
        builder.Property(m => m.By).HasMaxLength(StaffMember.NameMaxLength).IsRequired();
        builder.Property(m => m.ConfirmedBy).HasMaxLength(StaffMember.NameMaxLength);
        builder.HasOne<StockLocation>().WithMany().HasForeignKey(m => m.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StockReceipt>().WithMany().HasForeignKey(m => m.ReceiptId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => new { m.RmsMaterialId, m.LocationId });

        // A kit's line is taken off the card once.
        builder.HasOne<PackLine>().WithMany().HasForeignKey(m => m.PackLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => m.PackLineId).IsUnique();
    }
}
