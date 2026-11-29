using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>The Stock Adjustment Requests: a unique SAR number, a location kept while it has any, and an <c>xmin</c> version.</summary>
public sealed class StockAdjustmentConfiguration : IEntityTypeConfiguration<StockAdjustment>
{
    public void Configure(EntityTypeBuilder<StockAdjustment> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("ck_stock_adjustments_counted", "counted_grams >= 0"));
        builder.Property(a => a.Number).HasMaxLength(StockAdjustment.NumberMaxLength).IsRequired();
        builder.HasIndex(a => a.Number).IsUnique();
        builder.Property(a => a.RaisedBy).HasMaxLength(StaffMember.NameMaxLength).IsRequired();
        builder.Property(a => a.MaterialName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Lot).HasMaxLength(StockMovement.LotMaxLength).IsRequired();
        builder.Property(a => a.Cause).HasMaxLength(StockAdjustmentRules.CauseMaxLength);
        builder.Property(a => a.InvestigatedBy).HasMaxLength(StaffMember.NameMaxLength);
        builder.Property(a => a.DecidedBy).HasMaxLength(StaffMember.NameMaxLength);
        builder.Property(a => a.PostedBy).HasMaxLength(StaffMember.NameMaxLength);
        builder.Property(a => a.Version).IsRowVersion();
        builder.HasOne<StockLocation>().WithMany().HasForeignKey(a => a.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}
