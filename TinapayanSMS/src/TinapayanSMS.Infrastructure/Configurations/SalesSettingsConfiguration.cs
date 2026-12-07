using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Configurations;

/// <summary>Settings → Sales: one row at most, its rates in range.</summary>
public sealed class SalesSettingsConfiguration : IEntityTypeConfiguration<SalesSettings>
{
    public void Configure(EntityTypeBuilder<SalesSettings> builder)
    {
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.VatPercent).HasPrecision(5, 2);
        builder.Property(s => s.ScPwdDiscountPercent).HasPrecision(5, 2);
        builder.Property(s => s.Version).IsRowVersion();
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_sales_settings_one_row", $"id = {SalesSettings.SingletonId}");
            t.HasCheckConstraint("ck_sales_settings_rates", "vat_percent BETWEEN 0 AND 100 AND sc_pwd_discount_percent BETWEEN 0 AND 100");
        });
    }
}
