using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>The purchases: a unique PO number, an <c>xmin</c> version, kept with the requirement they buy for.</summary>
public sealed class PurchaseConfiguration : IEntityTypeConfiguration<Purchase>
{
    public void Configure(EntityTypeBuilder<Purchase> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("ck_purchases_costs", "estimated_cost >= 0 AND (confirmed_cost IS NULL OR confirmed_cost >= 0)"));
        builder.Property(p => p.Number).HasMaxLength(Purchase.NumberMaxLength).IsRequired();
        builder.HasIndex(p => p.Number).IsUnique();
        builder.Property(p => p.RaisedBy).HasMaxLength(StaffMember.NameMaxLength).IsRequired();
        builder.Property(p => p.Supplier).HasMaxLength(Purchase.TextMaxLength).IsRequired();
        builder.Property(p => p.DecidedBy).HasMaxLength(StaffMember.NameMaxLength);
        builder.Property(p => p.DeclineReason).HasMaxLength(Purchase.TextMaxLength);
        builder.Property(p => p.OrderedBy).HasMaxLength(StaffMember.NameMaxLength);
        builder.Property(p => p.Version).IsRowVersion();
        builder.HasOne<MaterialRequirement>().WithMany().HasForeignKey(p => p.MaterialRequirementId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(p => p.Lines).WithOne().HasForeignKey(l => l.PurchaseId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>A purchase's lines: grams above 0.</summary>
public sealed class PurchaseLineConfiguration : IEntityTypeConfiguration<PurchaseLine>
{
    public void Configure(EntityTypeBuilder<PurchaseLine> builder)
    {
        builder.ToTable(t => t.HasCheckConstraint("ck_purchase_lines_grams", "grams > 0"));
        builder.Property(l => l.MaterialName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.BuyText).HasMaxLength(60).IsRequired();
    }
}
