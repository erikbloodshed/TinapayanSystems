using Microsoft.EntityFrameworkCore;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure;

public sealed class TinapayanPreweighDbContext : DbContext
{
    public TinapayanPreweighDbContext(DbContextOptions<TinapayanPreweighDbContext> options)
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
    /// Points <paramref name="options"/> at PostgreSQL 18 with snake_case table and column names. The app, `dotnet ef` and
    /// the tests all come through here.
    /// </summary>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql.SetPostgresVersion(18, 0)).UseSnakeCaseNamingConvention();

    /// <summary>The options <see cref="Configure"/> builds, for a context made by hand rather than by the factory.</summary>
    public static DbContextOptions<TinapayanPreweighDbContext> CreateOptions(string connectionString) =>
        (DbContextOptions<TinapayanPreweighDbContext>)Configure(new DbContextOptionsBuilder<TinapayanPreweighDbContext>(), connectionString).Options;

    public DbSet<ComponentGroup> ComponentGroups => Set<ComponentGroup>();

    public DbSet<GroupAssignment> GroupAssignments => Set<GroupAssignment>();

    public DbSet<PrepSession> PrepSessions => Set<PrepSession>();

    public DbSet<Pack> Packs => Set<Pack>();

    public DbSet<PackLine> PackLines => Set<PackLine>();

    public DbSet<SavedPlan> SavedPlans => Set<SavedPlan>();

    public DbSet<SavedPlanLine> SavedPlanLines => Set<SavedPlanLine>();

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
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TinapayanPreweighDbContext).Assembly);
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
