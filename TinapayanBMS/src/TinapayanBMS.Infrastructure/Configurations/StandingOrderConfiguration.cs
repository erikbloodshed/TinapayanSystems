using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

public sealed class StandingOrderConfiguration : IEntityTypeConfiguration<StandingOrder>
{
    public void Configure(EntityTypeBuilder<StandingOrder> builder)
    {
        builder.Property(s => s.Name).HasMaxLength(StandingOrder.NameMaxLength).IsRequired();
        builder.Property(s => s.Fulfillment).HasConversion<string>().HasMaxLength(20);
        builder.Property(s => s.Notes).HasMaxLength(ProductionOrder.TextMaxLength);
        builder.Property(s => s.Version).IsRowVersion();
        builder.HasIndex(s => s.Name).IsUnique();
        builder.HasOne(s => s.Store).WithMany().HasForeignKey(s => s.StoreId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(s => s.Lines).WithOne().HasForeignKey(l => l.StandingOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_standing_orders_days", "days > 0");
            t.HasCheckConstraint("ck_standing_orders_dates", "end_date IS NULL OR end_date >= start_date");
        });
    }
}
