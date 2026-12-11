using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.Infrastructure.Configurations;

/// <summary>
/// The customers: the code and the name each unique ignoring case (the columns' collation), enums by name, and their own
/// prices, which go with them. The checks repeat CustomerRules' limits, for a write that doesn't come through it.
/// </summary>
public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.Property(c => c.Code).HasMaxLength(Customer.CodeMaxLength).IsRequired();
        builder.Property(c => c.Name).HasMaxLength(Customer.NameMaxLength).IsRequired();
        builder.Property(c => c.Kind).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Tin).HasMaxLength(Customer.TinMaxLength);
        builder.Property(c => c.BusinessStyle).HasMaxLength(Customer.NameMaxLength);
        builder.Property(c => c.Address).HasMaxLength(Customer.TextMaxLength);
        builder.Property(c => c.ContactPerson).HasMaxLength(Customer.ShortTextMaxLength);
        builder.Property(c => c.Phone).HasMaxLength(Customer.ShortTextMaxLength);
        builder.Property(c => c.Email).HasMaxLength(Customer.ShortTextMaxLength);
        builder.Property(c => c.VatTreatment).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.WithholdingTaxPercent).HasPrecision(5, 2);
        builder.Property(c => c.CreditLimit).HasPrecision(18, 2);
        builder.Property(c => c.ScPwdKind).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.ScPwdIdNumber).HasMaxLength(Customer.ShortTextMaxLength);
        builder.Property(c => c.Notes).HasMaxLength(Customer.TextMaxLength);
        builder.Property(c => c.Version).IsRowVersion();

        builder.HasMany(c => c.Prices).WithOne().HasForeignKey(p => p.CustomerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => c.Code).IsUnique();
        builder.HasIndex(c => c.Name).IsUnique();
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_customers_withholding_tax_percent", "withholding_tax_percent BETWEEN 0 AND 15");
            t.HasCheckConstraint("ck_customers_payment_terms_days", "payment_terms_days BETWEEN 0 AND 365");
            t.HasCheckConstraint("ck_customers_credit_limit", "credit_limit IS NULL OR credit_limit >= 0");
        });
    }
}

/// <summary>A product's price for one customer: one each, gone with the customer or the product.</summary>
public sealed class CustomerPriceConfiguration : IEntityTypeConfiguration<CustomerPrice>
{
    public void Configure(EntityTypeBuilder<CustomerPrice> builder)
    {
        builder.Property(p => p.Price).HasPrecision(18, 4);
        builder.HasOne<Product>().WithMany().HasForeignKey(p => p.ProductId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(p => new { p.CustomerId, p.ProductId }).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("ck_customer_prices_price", "price >= 0"));
    }
}
