using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.Infrastructure.Mms;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure;

/// <summary>
/// The app's database and every repository, registered the one way all their hosts register them: the app
/// (TinapayanRMS.Components' ServiceRegistration) and the two servers, the Recipe API and
/// the MCP server, so they reach the same database the same way. It's here, not in either app's project, because the
/// servers can't reference those.
/// </summary>
public static class DatabaseHost
{
    /// <summary>
    /// A host with <see cref="AddTinapayanRMSDatabase"/> on the connection string in the appsettings.json beside it, to the
    /// database the installation.ini beside it names when setup wrote one (<see cref="InstallationSettings"/>).
    /// </summary>
    public static IHostBuilder CreateBuilder() =>
        new HostBuilder()
            .ConfigureAppConfiguration(config =>
            {
                config.SetBasePath(AppContext.BaseDirectory);
                config.AddJsonFile("appsettings.json", optional: false, reloadOnChange: false);
                config.AddInstallationSettings(AppContext.BaseDirectory);
            })
            .ConfigureServices((context, services) => services.AddTinapayanRMSDatabase(context.Configuration));

    /// <summary>The database and the repositories, on <paramref name="configuration"/>'s ConnectionStrings:Default.</summary>
    public static IServiceCollection AddTinapayanRMSDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");

        // A factory, not AddDbContext: screen states outlive any one operation (one set for each
        // page the app's web view loads), so there's no natural request scope to hand a single DbContext to.
        // Each repository call creates and disposes its own short-lived context instead,
        // which also makes concurrent calls from different screens safe. The factory is also the
        // unit of work: inside one, every repository's context shares its one transaction.
        services.AddSingleton(new SharedTransactionDbContextFactory(connectionString));
        services.AddSingleton<IDbContextFactory<TinapayanRMSDbContext>>(provider => provider.GetRequiredService<SharedTransactionDbContextFactory>());
        services.AddSingleton<IUnitOfWork>(provider => provider.GetRequiredService<SharedTransactionDbContextFactory>());

        services.AddSingleton<IUnitOfMeasureRepository, UnitOfMeasureRepository>();
        services.AddSingleton<IRawMaterialCategoryRepository, RawMaterialCategoryRepository>();
        services.AddSingleton<IProductCategoryRepository, ProductCategoryRepository>();
        services.AddSingleton<IProductTagRepository, ProductTagRepository>();
        services.AddSingleton<IRawMaterialRepository, RawMaterialRepository>();
        services.AddSingleton<IRawMaterialPriceHistoryRepository, RawMaterialPriceHistoryRepository>();
        services.AddSingleton<IRawMaterialBrandPriceRepository, RawMaterialBrandPriceRepository>();
        services.AddSingleton<IMmsPriceSource>(provider => new MmsPriceClient(provider.GetRequiredService<IViewStateStore>()));
        services.AddSingleton<IIngredientBomLineRepository, IngredientBomLineRepository>();
        services.AddSingleton<ISubRecipeRoleRepository, SubRecipeRoleRepository>();
        services.AddSingleton<ISubRecipeRepository, SubRecipeRepository>();
        services.AddSingleton<ISubRecipeLineRepository, SubRecipeLineRepository>();
        services.AddSingleton<IProductRepository, ProductRepository>();
        services.AddSingleton<IProductFolderRepository, ProductFolderRepository>();
        services.AddSingleton<IProductSubRecipeUsageRepository, ProductSubRecipeUsageRepository>();
        services.AddSingleton<IPackagingLineRepository, PackagingLineRepository>();
        services.AddSingleton<ICostingParametersRepository, CostingParametersRepository>();
        services.AddSingleton<ICostingDefaultsRepository, CostingDefaultsRepository>();
        services.AddSingleton<IMonthlyCostRepository, MonthlyCostRepository>();
        services.AddSingleton<IAccessSettingsRepository, AccessSettingsRepository>();
        services.AddSingleton<IPrintSettingsRepository, PrintSettingsRepository>();
        services.AddSingleton<IPackagingLinkRepository, PackagingLinkRepository>();
        services.AddSingleton<IProductVersionRepository, ProductVersionRepository>();
        services.AddSingleton<IPriceScenarioRepository, PriceScenarioRepository>();

        return services;
    }

    /// <summary>
    /// What brings the database up to this version (<see cref="IDatabaseUpdater"/>), and the backups it takes first, in
    /// <paramref name="backupsFolder"/>: the app's as it opens, and its --update-database's (<see cref="DatabaseUpdateCommand"/>).
    /// Not in <see cref="AddTinapayanRMSDatabase"/>: the Recipe API and the MCP server never change the database.
    /// Backups:ToolsFolder, when set, is the folder holding pg_dump and pg_restore; otherwise they're looked for.
    /// </summary>
    /// <param name="takenRecord">Where each backup taken is recorded, for the weekly proof (the app's view state), or nowhere.</param>
    public static IServiceCollection AddDatabaseUpdates(
        this IServiceCollection services, IConfiguration configuration, string backupsFolder, Func<IServiceProvider, IViewStateStore>? takenRecord = null)
    {
        services.AddSingleton<IAppDatabases>(provider => new DatabaseBackups(
            provider.GetRequiredService<IDbContextFactory<TinapayanRMSDbContext>>(),
            backupsFolder,
            configuration["Backups:ToolsFolder"],
            takenRecord: takenRecord?.Invoke(provider)));
        services.AddSingleton<IDatabaseBackups>(provider => provider.GetRequiredService<IAppDatabases>());
        services.AddSingleton<IDatabaseUpdater>(provider => new DatabaseUpdater(
            provider.GetRequiredService<IDbContextFactory<TinapayanRMSDbContext>>(),
            provider.GetRequiredService<IDatabaseBackups>(),
            InstallationSettings.MoveFromOf(configuration)));
        return services;
    }

    /// <summary>
    /// The app's --update-database (docs/adr/0023, <see cref="DatabaseUpdateCommand"/>) on <paramref name="configuration"/>'s
    /// database: the installed one, never a Windows user's choice in Settings → Databases.
    /// </summary>
    /// <param name="backupsFolder">Where the Before update backup goes: the business's backups folder, or a test's.</param>
    public static async Task<int> UpdateDatabaseAsync(
        IConfiguration configuration, string backupsFolder, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        await using var services = new ServiceCollection()
            .AddTinapayanRMSDatabase(configuration)
            .AddDatabaseUpdates(configuration, backupsFolder)
            .BuildServiceProvider();
        return await DatabaseUpdateCommand.RunAsync(
            services.GetRequiredService<IDatabaseUpdater>(),
            DatabaseUpdateCommand.RefusalsOf(DatabaseBackups.App.Words, DatabaseBackups.App.Oldest),
            InstallationSettings.DatabaseOf(configuration),
            backupsFolder,
            output,
            error,
            cancellationToken);
    }
}
