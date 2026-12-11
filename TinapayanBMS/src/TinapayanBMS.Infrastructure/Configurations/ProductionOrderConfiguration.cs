using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>
/// The Order Register's orders: each store numbers its own, so the number is unique per store; a standing order makes one
/// a day at most. Enums are kept by name, as the packs' status is.
/// </summary>
public sealed class ProductionOrderConfiguration : IEntityTypeConfiguration<ProductionOrder>
{
    public void Configure(EntityTypeBuilder<ProductionOrder> builder)
    {
        builder.Property(o => o.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Fulfillment).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.QaDecision).HasConversion<string>().HasMaxLength(30);
        builder.Property(o => o.OrderNumber).HasMaxLength(ProductionOrder.OrderNumberMaxLength).IsRequired();
        builder.Property(o => o.CustomerName).HasMaxLength(ProductionOrder.NameMaxLength);
        builder.Property(o => o.QaDecidedBy).HasMaxLength(ProductionOrder.NameMaxLength);
        builder.Property(o => o.AlternativeOffered).HasMaxLength(ProductionOrder.TextMaxLength);
        builder.Property(o => o.NotAcceptedReason).HasMaxLength(ProductionOrder.TextMaxLength);
        builder.Property(o => o.QaConditions).HasMaxLength(ProductionOrder.TextMaxLength);
        builder.Property(o => o.Notes).HasMaxLength(ProductionOrder.TextMaxLength);
        builder.Property(o => o.Version).IsRowVersion();

        builder.HasOne(o => o.Store).WithMany().HasForeignKey(o => o.StoreId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductionOrder>().WithMany().HasForeignKey(o => o.ChangeOfOrderId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<StandingOrder>().WithMany().HasForeignKey(o => o.StandingOrderId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.ProductionOrderId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(o => new { o.StoreId, o.OrderNumber }).IsUnique();
        builder.HasIndex(o => new { o.StandingOrderId, o.NeededOn }).IsUnique();
        builder.HasIndex(o => o.NeededOn);
    }
}
