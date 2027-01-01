using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Postgres;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Infrastructure.Repositories;

namespace TinapayanSMS.Infrastructure;

public sealed class TinapayanSMSDbContext : DbContext
{
    public TinapayanSMSDbContext(DbContextOptions<TinapayanSMSDbContext> options)
        : base(options)
    {
    }

    /// <summary>A decimal's places unless its column says otherwise: prices to 4, as TinapayanRMS keeps its own; money to 2.</summary>
    public const int DecimalScale = 4;

    /// <summary>
    /// Every string column's collation: case-insensitive but accent-sensitive, as TinapayanRMS's. The unique codes and names
    /// rely on it ("bakery" is a duplicate of "Bakery"). PostgreSQL's own collations are case-sensitive, hence this ICU one.
    /// </summary>
    public const string CaseInsensitiveCollation = "case_insensitive";

    /// <summary>
    /// The app's section of its database: the PostgreSQL schema its tables are in (DatabaseSections), which every connection
    /// made here names. No entity, migration or query names it.
    /// </summary>
    public const string Section = "sms";

    /// <summary>The section a connection names: <see cref="Section"/>, but for a restore's, which fills another beside it.</summary>
    private static string SectionOf(string connectionString) => DatabaseSections.Of(connectionString) ?? Section;

    /// <summary>
    /// Points <paramref name="options"/> at PostgreSQL 19 or later with snake_case table and column names. The app, `dotnet
    /// ef`, the Sales Order API and the tests all come through here. Applying the migrations also fills in what a table new
    /// to the database holds of the data already there (EF Core's seeding): the products' categories.
    /// </summary>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(DatabaseSections.In(connectionString, Section), npgsql => npgsql.SetPostgresVersion(19, 0).InSection(SectionOf(connectionString))).UseSnakeCaseNamingConvention()
            .UseSeeding((dbContext, _) => ProductCategoryBackfill.Run(dbContext))
            .UseAsyncSeeding((dbContext, _, cancellationToken) => ProductCategoryBackfill.RunAsync(dbContext, cancellationToken));

    /// <summary>The options <see cref="Configure"/> builds, for a context made by hand rather than by the factory.</summary>
    public static DbContextOptions<TinapayanSMSDbContext> CreateOptions(string connectionString) =>
        (DbContextOptions<TinapayanSMSDbContext>)Configure(new DbContextOptionsBuilder<TinapayanSMSDbContext>(), connectionString).Options;

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<CustomerPrice> CustomerPrices => Set<CustomerPrice>();

    public DbSet<Product> Products => Set<Product>();

    /// <summary>Every product's category is one of these (ProductRepository adds a new one as it saves).</summary>
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();

    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();

    public DbSet<SalesOrderLine> SalesOrderLines => Set<SalesOrderLine>();

    /// <summary>What's been made for each day's orders (Reports → Production).</summary>
    public DbSet<ProductionCount> ProductionCounts => Set<ProductionCount>();

    /// <summary>The next number of each numbered form, a year at a time.</summary>
    public DbSet<FormSeries> FormSeries => Set<FormSeries>();

    /// <summary>Settings → Sales and Dates: one row at most (SalesSettings.SingletonId).</summary>
    public DbSet<SalesSettings> SalesSettings => Set<SalesSettings>();

    public DbSet<PrintSettings> PrintSettings => Set<PrintSettings>();

    /// <summary>The app's password and auto-lock: one row at most (AccessSettings.SingletonId).</summary>
    public DbSet<AccessSettings> AccessSettings => Set<AccessSettings>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasCollation(CaseInsensitiveCollation, locale: "und-u-ks-level2", provider: "icu", deterministic: false);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TinapayanSMSDbContext).Assembly);
    }

    /// <summary>
    /// Decimals to 4 places unless a column says otherwise; every string case-insensitive; every time the business's local
    /// time, as TinapayanRMS keeps its times, so an order's times read as the clock on the wall said.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(18, DecimalScale);
        configurationBuilder.Properties<string>().UseCollation(CaseInsensitiveCollation);
        configurationBuilder.Properties<DateTime>().HaveColumnType("timestamp without time zone");
    }
}
