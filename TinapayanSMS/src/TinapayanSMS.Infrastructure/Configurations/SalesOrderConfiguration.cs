using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Configurations;

/// <summary>
/// The sales orders: the number unique, and there on every order but a draft (PostgreSQL lets any number of drafts
/// share the unique index with none); enums by name; money to the centavo, rates to two places; the totals in the
/// order's own row (columns totals_*). A customer or product on an order can't be deleted (Restrict): it's made inactive.
/// </summary>
public sealed class SalesOrderConfiguration : IEntityTypeConfiguration<SalesOrder>
{
    public void Configure(EntityTypeBuilder<SalesOrder> builder)
    {
        builder.Property(o => o.Number).HasMaxLength(SalesOrder.NumberMaxLength);
        builder.Property(o => o.Fulfillment).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.DeliveryAddress).HasMaxLength(SalesOrder.TextMaxLength);
        builder.Property(o => o.CustomerName).HasMaxLength(Customer.NameMaxLength).IsRequired();
        builder.Property(o => o.CustomerTin).HasMaxLength(Customer.TinMaxLength);
        builder.Property(o => o.CustomerAddress).HasMaxLength(Customer.TextMaxLength);
        builder.Property(o => o.CustomerReference).HasMaxLength(SalesOrder.ShortTextMaxLength);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.VatTreatment).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.VatPercent).HasPrecision(5, 2);
        builder.Property(o => o.ScPwdDiscountPercent).HasPrecision(5, 2);
        builder.Property(o => o.WithholdingTaxPercent).HasPrecision(5, 2);
        builder.Property(o => o.OrderDiscountPercent).HasPrecision(5, 2);
        builder.Property(o => o.ScPwdKind).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.ScPwdName).HasMaxLength(SalesOrder.ShortTextMaxLength);
        builder.Property(o => o.ScPwdIdNumber).HasMaxLength(SalesOrder.ShortTextMaxLength);
        builder.Property(o => o.Notes).HasMaxLength(SalesOrder.TextMaxLength);
        builder.Property(o => o.CancelReason).HasMaxLength(SalesOrder.TextMaxLength);
        builder.Property(o => o.Version).IsRowVersion();

        builder.ComplexProperty(o => o.Totals, totals =>
        {
            totals.Property(t => t.GrossAmount).HasPrecision(18, 2);
            totals.Property(t => t.DiscountAmount).HasPrecision(18, 2);
            totals.Property(t => t.LessVatAmount).HasPrecision(18, 2);
            totals.Property(t => t.ScPwdDiscountAmount).HasPrecision(18, 2);
            totals.Property(t => t.VatableSales).HasPrecision(18, 2);
            totals.Property(t => t.VatAmount).HasPrecision(18, 2);
            totals.Property(t => t.VatExemptSales).HasPrecision(18, 2);
            totals.Property(t => t.ZeroRatedSales).HasPrecision(18, 2);
            totals.Property(t => t.TotalAmount).HasPrecision(18, 2);
            totals.Property(t => t.WithholdingTaxAmount).HasPrecision(18, 2);
            totals.Property(t => t.AmountDue).HasPrecision(18, 2);
        });

        builder.HasOne(o => o.Customer).WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.SalesOrderId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(o => o.Number).IsUnique();
        builder.HasIndex(o => o.OrderDate);
        builder.HasIndex(o => o.ChangedAt);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_sales_orders_rates", "vat_percent BETWEEN 0 AND 100 AND sc_pwd_discount_percent BETWEEN 0 AND 100 AND withholding_tax_percent BETWEEN 0 AND 15 AND order_discount_percent BETWEEN 0 AND 100");
            t.HasCheckConstraint("ck_sales_orders_cancelled", "(status = 'Cancelled') = (cancelled_at IS NOT NULL)");
            t.HasCheckConstraint("ck_sales_orders_number", "status = 'Draft' OR number IS NOT NULL");
        });
    }
}

/// <summary>A sales order's lines: one place each, a quantity above 0, a price and a discount in range.</summary>
public sealed class SalesOrderLineConfiguration : IEntityTypeConfiguration<SalesOrderLine>
{
    public void Configure(EntityTypeBuilder<SalesOrderLine> builder)
    {
        builder.Property(l => l.ProductCode).HasMaxLength(Product.CodeMaxLength).IsRequired();
        builder.Property(l => l.ProductName).HasMaxLength(Product.NameMaxLength).IsRequired();
        builder.Property(l => l.Unit).HasMaxLength(Product.UnitMaxLength).IsRequired();
        builder.Property(l => l.UnitPrice).HasPrecision(18, 4);
        builder.Property(l => l.DiscountPercent).HasPrecision(5, 2);
        builder.Property(l => l.Amount).HasPrecision(18, 2);
        builder.HasOne<Product>().WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(l => new { l.SalesOrderId, l.SortOrder }).IsUnique();
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_sales_order_lines_quantity", "quantity > 0");
            t.HasCheckConstraint("ck_sales_order_lines_unit_price", "unit_price >= 0");
            t.HasCheckConstraint("ck_sales_order_lines_discount", "discount_percent BETWEEN 0 AND 100 AND (NOT is_sc_pwd OR discount_percent = 0)");
        });
    }
}
