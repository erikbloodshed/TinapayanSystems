using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Configurations;

/// <summary>A rule per RMS product, keyed by RMS's id as a mix's division is, so a sync that replaces the copy keeps it.</summary>
public sealed class ProductRuleConfiguration : IEntityTypeConfiguration<ProductRule>
{
    public void Configure(EntityTypeBuilder<ProductRule> builder)
    {
        builder.HasKey(r => r.RmsProductId);
        builder.Property(r => r.RmsProductId).ValueGeneratedNever();
        builder.Property(r => r.CachedName).HasMaxLength(Pack.NameMaxLength).IsRequired();
        builder.Property(r => r.ChillerSpace).HasMaxLength(ProductRule.TextMaxLength);
        builder.Property(r => r.HoldingTemperature).HasMaxLength(ProductRule.TextMaxLength);
        builder.Property(r => r.TransportNeeds).HasMaxLength(ProductRule.TextMaxLength);
        builder.Property(r => r.StorageInstructions).HasMaxLength(ProductRule.TextMaxLength);
        builder.Property(r => r.Version).IsRowVersion();
        builder.ToTable(t =>
        {
            t.HasCheckConstraint(
                "ck_product_rules_minimum_notice_hours",
                $"minimum_notice_hours IS NULL OR (minimum_notice_hours >= 0 AND minimum_notice_hours <= {ProductRuleRules.MaxHours})");
            t.HasCheckConstraint(
                "ck_product_rules_max_hours_to_customer",
                $"max_hours_to_customer IS NULL OR (max_hours_to_customer >= 1 AND max_hours_to_customer <= {ProductRuleRules.MaxHours})");
            t.HasCheckConstraint("ck_product_rules_daily_capacity", "daily_capacity IS NULL OR daily_capacity > 0");
            t.HasCheckConstraint("ck_product_rules_max_per_day", "max_per_day IS NULL OR max_per_day > 0");
        });
    }
}
