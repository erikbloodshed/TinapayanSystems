using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>An order on a plan: one plan at most, so no order is made twice.</summary>
public sealed class SavedPlanOrderConfiguration : IEntityTypeConfiguration<SavedPlanOrder>
{
    public void Configure(EntityTypeBuilder<SavedPlanOrder> builder)
    {
        builder.HasKey(o => new { o.SavedPlanId, o.ProductionOrderId });
        builder.HasIndex(o => o.ProductionOrderId).IsUnique();
        builder.HasOne<ProductionOrder>().WithMany().HasForeignKey(o => o.ProductionOrderId).OnDelete(DeleteBehavior.Cascade);
    }
}
