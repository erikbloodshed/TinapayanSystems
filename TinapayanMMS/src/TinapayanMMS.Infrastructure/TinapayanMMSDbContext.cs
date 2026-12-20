using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Postgres;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure;

/// <summary>
/// MMS's database (docs/adr/0008-postgresql-reached-by-the-server-alone.md), reached by MMS Server alone: PostgreSQL 19
/// through Npgsql, every table and column snake_case, every text column compared without case, every decimal
/// numeric(18,4) unless its configuration says otherwise, every DateTime local time. Set up in one place,
/// <see cref="Configure(DbContextOptionsBuilder, string)"/>, which the server, the design-time factory and the tests share.
/// </summary>
public sealed class TinapayanMMSDbContext(DbContextOptions<TinapayanMMSDbContext> options) : DbContext(options)
{
    /// <summary>The ICU collation every text column uses: case-insensitive, so names unique ignoring case stay so.</summary>
    public const string CaseInsensitiveCollation = "case_insensitive";

    /// <summary>The decimal places a stored decimal keeps unless its configuration says otherwise.</summary>
    public const int DecimalScale = 4;

    /// <summary>The clock the stamps read: the server's, or a test's.</summary>
    public TimeProvider Clock { get; init; } = TimeProvider.System;

    public DbSet<User> Users => Set<User>();

    public DbSet<UserAccessRight> UserAccessRights => Set<UserAccessRight>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<AppKey> AppKeys => Set<AppKey>();

    public DbSet<SecuritySettings> SecuritySettings => Set<SecuritySettings>();

    public DbSet<FormSeries> FormSeries => Set<FormSeries>();

    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();

    public DbSet<ItemCategory> ItemCategories => Set<ItemCategory>();

    public DbSet<Location> Locations => Set<Location>();

    public DbSet<Department> Departments => Set<Department>();

    public DbSet<StoresSettings> StoresSettings => Set<StoresSettings>();

    public DbSet<TaxingScheme> TaxingSchemes => Set<TaxingScheme>();

    public DbSet<PrintSettings> PrintSettings => Set<PrintSettings>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<Item> Items => Set<Item>();

    public DbSet<ItemUnitChange> ItemUnitChanges => Set<ItemUnitChange>();


    public DbSet<StockLevel> StockLevels => Set<StockLevel>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();

    public DbSet<ReceivedLine> ReceivedLines => Set<ReceivedLine>();

    public DbSet<Requisition> Requisitions => Set<Requisition>();

    public DbSet<Release> Releases => Set<Release>();

    public DbSet<StoresReturn> StoresReturns => Set<StoresReturn>();

    public DbSet<MaterialTransfer> MaterialTransfers => Set<MaterialTransfer>();

    public DbSet<StockReturn> StockReturns => Set<StockReturn>();

    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();

    public DbSet<CountSheet> CountSheets => Set<CountSheet>();

    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();

    /// <summary>Now, local time, at the microsecond PostgreSQL keeps, so a stamp read back equals the one written.</summary>
    public DateTime LocalNow() => ToStoredPrecision(Clock.GetLocalNow().DateTime);

    public static DateTime ToStoredPrecision(DateTime time) => time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMicrosecond));

    /// <summary>
    /// The app's section of its database: the PostgreSQL schema its tables are in (DatabaseSections), which every connection
    /// made here names. No entity, migration or query names it.
    /// </summary>
    public const string Section = "mms";

    /// <summary>The section a connection names: <see cref="Section"/>, but for a restore's, which fills another beside it.</summary>
    private static string SectionOf(string connectionString) => DatabaseSections.Of(connectionString) ?? Section;

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(DatabaseSections.In(connectionString, Section), npgsql => npgsql.SetPostgresVersion(19, 0).InSection(SectionOf(connectionString))).UseSnakeCaseNamingConvention();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, DbConnection connection) =>
        options.UseNpgsql(connection, npgsql => npgsql.SetPostgresVersion(19, 0).InSection(SectionOf(connection.ConnectionString))).UseSnakeCaseNamingConvention();

    public static DbContextOptions<TinapayanMMSDbContext> CreateOptions(string connectionString) =>
        (DbContextOptions<TinapayanMMSDbContext>)Configure(new DbContextOptionsBuilder<TinapayanMMSDbContext>(), connectionString).Options;

    public static DbContextOptions<TinapayanMMSDbContext> CreateOptions(DbConnection connection) =>
        (DbContextOptions<TinapayanMMSDbContext>)Configure(new DbContextOptionsBuilder<TinapayanMMSDbContext>(), connection).Options;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasCollation(CaseInsensitiveCollation, locale: "und-u-ks-level2", provider: "icu", deterministic: false);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TinapayanMMSDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(18, DecimalScale);
        configurationBuilder.Properties<string>().UseCollation(CaseInsensitiveCollation);
        configurationBuilder.Properties<DateTime>().HaveColumnType("timestamp without time zone");
    }
}
