using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Tests.Rules;

/// <summary>What a customer, a product and Settings → Sales and Dates must hold to be saved, each refusal saying what to put right.</summary>
public class RecordRulesTests
{
    [Test]
    public void The_business_own_customers_and_products_can_be_saved()
    {
        var business = Customer();
        var senior = Customer();
        senior.Kind = CustomerKind.Individual;
        senior.ScPwdKind = ScPwdKind.SeniorCitizen;
        senior.ScPwdIdNumber = "SC-12345";
        var unlimited = Customer();
        unlimited.CreditLimit = null;
        unlimited.Email = "  ";

        foreach (var customer in new[] { business, senior, unlimited })
        {
            var save = () => CustomerRules.EnsureValid(customer);
            save.Should().NotThrow();
        }

        var product = () => ProductRules.EnsureValid(Product());
        var fromStock = () => ProductRules.EnsureValid(new Product { Code = "DRK-001", Name = "Bottled Water", Unit = "btl", Price = 15m });
        product.Should().NotThrow();
        fromStock.Should().NotThrow();
    }

    [Test]
    [MethodDataSource(nameof(CustomerRefusals))]
    public void A_customer_that_cant_be_saved_says_what_to_put_right(Action<Customer> change, string message)
    {
        var customer = Customer();
        change(customer);

        var save = () => CustomerRules.EnsureValid(customer);

        save.Should().Throw<BusinessRuleException>().WithMessage(message);
    }

    public static IEnumerable<Func<(Action<Customer>, string)>> CustomerRefusals()
    {
        yield return () => (c => c.Code = " ", "The customer's code is required.");
        yield return () => (c => c.Name = string.Empty, "The customer's name is required.");
        yield return () => (c => c.Code = new string('C', Domain.Entities.Customer.CodeMaxLength + 1), "The customer's code can be at most 20 characters.");
        yield return () => (c => c.Tin = new string('9', Domain.Entities.Customer.TinMaxLength + 1), "The TIN can be at most 20 characters.");
        yield return () => (c => c.Email = "kainan at gmail", "kainan at gmail is not an email address.");
        yield return () => (c => c.WithholdingTaxPercent = -1m, "The withholding tax must be from 0 to 15%.");
        yield return () => (c => c.WithholdingTaxPercent = 15.01m, "The withholding tax must be from 0 to 15%.");
        yield return () => (c => c.PaymentTermsDays = CustomerRules.MaxPaymentTermsDays + 1, "The payment terms must be from 0 to 365 days.");
        yield return () => (c => c.CreditLimit = -0.01m, "The credit limit cannot be below 0*");
        yield return () => (c => c.ScPwdKind = ScPwdKind.Pwd, "A Senior Citizen or PWD customer needs their card's ID number.");
        yield return () => (c => c.Prices.Add(new CustomerPrice { ProductId = 2, Price = -1m }), "A customer's price must be from 0 to 10,000,000.");
        yield return () => (c => c.Prices.Add(new CustomerPrice { ProductId = 1, Price = 4m }), "A product can have one price for a customer*");
    }

    [Test]
    [MethodDataSource(nameof(ProductRefusals))]
    public void A_product_that_cant_be_saved_says_what_to_put_right(Action<Product> change, string message)
    {
        var product = Product();
        change(product);

        var save = () => ProductRules.EnsureValid(product);

        save.Should().Throw<BusinessRuleException>().WithMessage(message);
    }

    public static IEnumerable<Func<(Action<Product>, string)>> ProductRefusals()
    {
        yield return () => (p => p.Code = string.Empty, "The product's code is required.");
        yield return () => (p => p.Name = " ", "The product's name is required.");
        yield return () => (p => p.Unit = string.Empty, "The unit is required.");
        yield return () => (p => p.Category = new string('B', Domain.Entities.Product.CategoryMaxLength + 1), "The category can be at most 60 characters.");
        yield return () => (p => p.Price = -0.01m, "The price must be from 0 to 10,000,000.");
        yield return () => (p => p.Price = SalesOrderRules.MaxUnitPrice + 0.01m, "The price must be from 0 to 10,000,000.");
        yield return () => (p => p.RmsProductId = 0, "A TinapayanRMS product's id is a number above 0*");
    }

    [Test]
    public void A_product_with_no_category_is_filed_as_uncategorized()
    {
        ProductRules.FolderOf(null).Should().Be(ProductRules.Uncategorized);
        ProductRules.FolderOf("  ").Should().Be(ProductRules.Uncategorized);
        ProductRules.FolderOf(" Bread ").Should().Be("Bread");
    }

    [Test]
    public void A_new_customers_code_is_the_next_C_number_after_the_highest()
    {
        CustomerRules.NextCode([]).Should().Be("C-0001");
        CustomerRules.NextCode(["C-0001", "c-0009", "JOLLY-MKT", "C-0002"]).Should().Be("C-0010", "a code of the business's own counts for nothing");
    }

    [Test]
    public void The_vat_rate_and_the_senior_citizens_discount_are_from_0_to_100_percent()
    {
        var defaults = () => SalesSettingsRules.EnsureValid(new SalesSettings());
        var noVat = () => SalesSettingsRules.EnsureValid(new SalesSettings { VatPercent = 0m });
        var vat = () => SalesSettingsRules.EnsureValid(new SalesSettings { VatPercent = 100.5m });
        var discount = () => SalesSettingsRules.EnsureValid(new SalesSettings { ScPwdDiscountPercent = -5m });

        defaults.Should().NotThrow();
        noVat.Should().NotThrow();
        vat.Should().Throw<BusinessRuleException>().WithMessage("The VAT rate must be from 0 to 100%.");
        discount.Should().Throw<BusinessRuleException>().WithMessage("The Senior Citizen or PWD discount must be from 0 to 100%.");
    }

    private static Customer Customer() => new()
    {
        Code = "C-0001",
        Name = "Kainan sa Kanto",
        Kind = CustomerKind.Business,
        Tin = "123-456-789-00000",
        Email = "orders@kainan.example",
        WithholdingTaxPercent = 1m,
        PaymentTermsDays = 30,
        CreditLimit = 50_000m,
        Prices = [new CustomerPrice { ProductId = 1, Price = 4.5m }],
    };

    private static Product Product() => new()
    {
        Code = "PAN-001",
        Name = "Pandesal",
        Category = "Bread",
        Unit = "pc",
        Price = 5m,
        RmsProductId = 1,
    };
}
