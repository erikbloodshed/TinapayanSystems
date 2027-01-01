using Microsoft.EntityFrameworkCore;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Infrastructure;

namespace TinapayanSMS.Tests.Common.Fixtures;

/// <summary>
/// The base of every test class on a database: the database is emptied before each test (Respawn), and contexts, a
/// factory and seeding helpers are made on it.
/// <para>
/// Each concrete class names its collection itself, as TinapayanRMS's do: [NotInParallel(DatabaseCollection.Name)] and
/// [ClassDataSource&lt;DatabaseFixture&gt;(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]. Without NotInParallel
/// the class's tests would run side by side against one database, each resetting it under the others; without the keyed
/// ClassDataSource, TUnit has no fixture to construct it with.
/// </para>
/// </summary>
public abstract class PersistenceTestBase(DatabaseFixtureBase fixture)
{
    protected static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    /// <summary>Empties the test database before each test.</summary>
    [Before(Test)]
    public Task ResetDatabaseAsync() => fixture.ResetAsync();

    protected TinapayanSMSDbContext CreateDbContext() => new(TinapayanSMSDbContext.CreateOptions(fixture.ConnectionString));

    /// <summary>A factory on the test database, as the app's host registers one on its own.</summary>
    protected IDbContextFactory<TinapayanSMSDbContext> CreateDbContextFactory() => new TestDbContextFactory(fixture.ConnectionString);

    /// <summary>
    /// A product, saved straight to the database: vatable and active unless said otherwise. Its category is added to the
    /// product categories if it isn't one yet, as the app keeps every product's.
    /// </summary>
    protected async Task<Product> AddProductAsync(
        string code, string name, decimal price, string? category = "Breads", bool isVatable = true, bool isActive = true, int? rmsProductId = null)
    {
        await using var dbContext = CreateDbContext();
        if (category is not null)
        {
            await dbContext.Database.ExecuteSqlAsync($"INSERT INTO product_categories (name) VALUES ({category}) ON CONFLICT DO NOTHING", Cancellation);
        }

        var product = new Product
        {
            Code = code, Name = name, Price = price, Category = category, IsVatable = isVatable, IsActive = isActive, RmsProductId = rmsProductId,
        };
        dbContext.Products.Add(product);
        await dbContext.SaveChangesAsync(Cancellation);
        return product;
    }

    /// <summary>Sets the code format of the category named <paramref name="name"/>, adding it if it isn't one yet.</summary>
    protected async Task SetCodeFormatAsync(string name, string? codeFormat)
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Database.ExecuteSqlAsync(
            $"INSERT INTO product_categories (name, code_format) VALUES ({name}, {codeFormat}) ON CONFLICT (name) DO UPDATE SET code_format = excluded.code_format",
            Cancellation);
    }

    /// <summary>A customer, saved straight to the database, with its own prices (product id, price) if given.</summary>
    protected async Task<Customer> AddCustomerAsync(
        string code,
        string name,
        CustomerKind kind = CustomerKind.Business,
        VatTreatment vat = VatTreatment.Regular,
        decimal withholdingTaxPercent = 0m,
        bool isActive = true,
        params (int ProductId, decimal Price)[] prices)
    {
        await using var dbContext = CreateDbContext();
        var customer = new Customer
        {
            Code = code, Name = name, Kind = kind, VatTreatment = vat, WithholdingTaxPercent = withholdingTaxPercent, IsActive = isActive,
            Prices = [.. prices.Select(p => new CustomerPrice { ProductId = p.ProductId, Price = p.Price })],
        };
        dbContext.Customers.Add(customer);
        await dbContext.SaveChangesAsync(Cancellation);
        return customer;
    }

    /// <summary>
    /// The business's catalog and two customers: Pandesal (₱5, Breads, RMS product 1) and Ensaymada (₱35, Pastries); Kainan sa
    /// Kanto C-0001 (a business with 1% withholding, paying ₱4.50 for Pandesal) and Nena Cruz C-0002 (an individual with a
    /// Senior Citizen's card, SC-12345).
    /// </summary>
    protected async Task<(Product Pandesal, Product Ensaymada, Customer Business, Customer Senior)> AddBusinessAsync()
    {
        var pandesal = await AddProductAsync("PAN-001", "Pandesal", 5m, rmsProductId: 1);
        var ensaymada = await AddProductAsync("PAS-001", "Ensaymada", 35m, "Pastries");
        var business = await AddCustomerAsync("C-0001", "Kainan sa Kanto", withholdingTaxPercent: 1m, prices: (pandesal.Id, 4.5m));
        var senior = await AddCustomerAsync("C-0002", "Nena Cruz", CustomerKind.Individual);
        await using (var dbContext = CreateDbContext())
        {
            var saved = await dbContext.Customers.SingleAsync(c => c.Id == senior.Id, Cancellation);
            saved.ScPwdKind = ScPwdKind.SeniorCitizen;
            saved.ScPwdIdNumber = "SC-12345";
            await dbContext.SaveChangesAsync(Cancellation);
            senior = saved;
        }

        return (pandesal, ensaymada, business, senior);
    }
}
