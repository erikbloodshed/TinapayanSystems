using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Postgres;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure;

public sealed class TinapayanBMSDbContext : DbContext
{
    public TinapayanBMSDbContext(DbContextOptions<TinapayanBMSDbContext> options)
        : base(options)
    {
    }

    /// <summary>Grams at 4 places, as TinapayanRMS stores them, so a half batch of any line is exact.</summary>
    public const int DecimalScale = 4;

    /// <summary>
    /// Every string column's collation: case-insensitive but accent-sensitive, as TinapayanRMS's. The unique group name
    /// relies on it ("dry" is a duplicate of "Dry"). PostgreSQL's own collations are case-sensitive, hence this ICU one.
    /// </summary>
    public const string CaseInsensitiveCollation = "case_insensitive";

    /// <summary>
    /// The app's section of its database: the PostgreSQL schema its tables are in (DatabaseSections), which every connection
    /// made here names. No entity, migration or query names it.
    /// </summary>
    public const string Section = "bms";

    /// <summary>The section a connection names: <see cref="Section"/>, but for a restore's, which fills another beside it.</summary>
    private static string SectionOf(string connectionString) => DatabaseSections.Of(connectionString) ?? Section;

    /// <summary>
    /// Points <paramref name="options"/> at PostgreSQL 19 with snake_case table and column names. The app, `dotnet ef` and
    /// the tests all come through here.
    /// </summary>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(DatabaseSections.In(connectionString, Section), npgsql => npgsql.SetPostgresVersion(19, 0).InSection(SectionOf(connectionString))).UseSnakeCaseNamingConvention();

    /// <summary>The options <see cref="Configure"/> builds, for a context made by hand rather than by the factory.</summary>
    public static DbContextOptions<TinapayanBMSDbContext> CreateOptions(string connectionString) =>
        (DbContextOptions<TinapayanBMSDbContext>)Configure(new DbContextOptionsBuilder<TinapayanBMSDbContext>(), connectionString).Options;

    public DbSet<ComponentGroup> ComponentGroups => Set<ComponentGroup>();

    public DbSet<MixLinePart> MixLineParts => Set<MixLinePart>();

    public DbSet<DividedMix> DividedMixes => Set<DividedMix>();

    public DbSet<PrintSettings> PrintSettings => Set<PrintSettings>();

    public DbSet<PrepSession> PrepSessions => Set<PrepSession>();

    public DbSet<Pack> Packs => Set<Pack>();

    public DbSet<PackLine> PackLines => Set<PackLine>();

    public DbSet<SavedPlan> SavedPlans => Set<SavedPlan>();

    public DbSet<SavedPlanLine> SavedPlanLines => Set<SavedPlanLine>();

    /// <summary>The accepted orders a Production Schedule is made from.</summary>
    public DbSet<SavedPlanOrder> SavedPlanOrders => Set<SavedPlanOrder>();

    /// <summary>The next number of each pre-numbered form, a year at a time.</summary>
    public DbSet<FormSeries> FormSeries => Set<FormSeries>();

    /// <summary>The Daily Check Log's scale checks and chiller readings, and the days QA reviewed.</summary>
    public DbSet<DailyCheck> DailyChecks => Set<DailyCheck>();

    public DbSet<DailyCheckReview> DailyCheckReviews => Set<DailyCheckReview>();

    /// <summary>The Batch Sheets issued from approved Production Schedules.</summary>
    public DbSet<BatchSheet> BatchSheets => Set<BatchSheet>();

    // The Order Register (SOP-PRD-001) and what it's checked against.

    public DbSet<Store> Stores => Set<Store>();

    public DbSet<ProductRule> ProductRules => Set<ProductRule>();

    public DbSet<ProductionOrder> ProductionOrders => Set<ProductionOrder>();

    public DbSet<ProductionOrderLine> ProductionOrderLines => Set<ProductionOrderLine>();

    public DbSet<StandingOrder> StandingOrders => Set<StandingOrder>();

    public DbSet<StandingOrderLine> StandingOrderLines => Set<StandingOrderLine>();

    /// <summary>The batches saved by name on the Batches screen.</summary>
    public DbSet<SavedBatch> SavedBatches => Set<SavedBatch>();

    public DbSet<SavedBatchMember> SavedBatchMembers => Set<SavedBatchMember>();

    /// <summary>The staff who sign for the order procedure's steps.</summary>
    public DbSet<StaffMember> Staff => Set<StaffMember>();

    // The stock (SOP-PRD-001, steps 6–13): where it's kept, its stock cards' lines, and the deliveries received.

    public DbSet<StockLocation> StockLocations => Set<StockLocation>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<StockReceipt> StockReceipts => Set<StockReceipt>();

    public DbSet<StockReceiptLine> StockReceiptLines => Set<StockReceiptLine>();

    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();

    public DbSet<MaterialRequirement> MaterialRequirements => Set<MaterialRequirement>();

    public DbSet<MaterialRequirementLine> MaterialRequirementLines => Set<MaterialRequirementLine>();

    public DbSet<Purchase> Purchases => Set<Purchase>();

    public DbSet<PurchaseLine> PurchaseLines => Set<PurchaseLine>();

    public DbSet<MaterialRequisition> MaterialRequisitions => Set<MaterialRequisition>();

    /// <summary>Settings → Orders: one row at most (OrderSettings.SingletonId).</summary>
    public DbSet<OrderSettings> OrderSettings => Set<OrderSettings>();

    /// <summary>The app's password and auto-lock: one row at most (AccessSettings.SingletonId).</summary>
    public DbSet<AccessSettings> AccessSettings => Set<AccessSettings>();

    // The copy from TinapayanRMS (RecipeCopyRepository), every sync replacing it whole.

    public DbSet<RecipeCategory> RecipeCategories => Set<RecipeCategory>();

    public DbSet<RecipeIngredient> RecipeIngredients => Set<RecipeIngredient>();

    public DbSet<RecipeBomLine> RecipeBomLines => Set<RecipeBomLine>();

    public DbSet<RecipeMix> RecipeMixes => Set<RecipeMix>();

    public DbSet<RecipeMixLine> RecipeMixLines => Set<RecipeMixLine>();

    public DbSet<RecipeProduct> RecipeProducts => Set<RecipeProduct>();

    public DbSet<RecipeProductComponent> RecipeProductComponents => Set<RecipeProductComponent>();

    public DbSet<RecipeProductPackaging> RecipeProductPackaging => Set<RecipeProductPackaging>();

    public DbSet<RecipeMaterial> RecipeMaterials => Set<RecipeMaterial>();

    public DbSet<RecipeSection> RecipeSections => Set<RecipeSection>();

    public DbSet<RecipeSectionLine> RecipeSectionLines => Set<RecipeSectionLine>();

    public DbSet<RecipeSync> RecipeSyncs => Set<RecipeSync>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasCollation(CaseInsensitiveCollation, locale: "und-u-ks-level2", provider: "icu", deterministic: false);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TinapayanBMSDbContext).Assembly);
    }

    /// <summary>
    /// Grams to 4 places; every string case-insensitive; every time the shop's local time, as TinapayanRMS keeps its
    /// times, so a pack's prepared and use-by times read as the clock on the wall said.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(18, DecimalScale);
        configurationBuilder.Properties<string>().UseCollation(CaseInsensitiveCollation);
        configurationBuilder.Properties<DateTime>().HaveColumnType("timestamp without time zone");
    }
}
