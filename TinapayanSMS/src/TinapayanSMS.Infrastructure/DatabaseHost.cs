using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Infrastructure.Services;

namespace TinapayanSMS.Infrastructure;

/// <summary>
/// The app's database and every repository, registered the one way: the window's host (TinapayanSMS.Components'
/// ServiceRegistration) and the Sales Order API both call it, as TinapayanRMS's app and servers call theirs.
/// </summary>
public static class DatabaseHost
{
    /// <summary>
    /// A host with the app's configuration (appsettings.json beside the program, then the installation.ini setup writes)
    /// and the database: what the Sales Order API is built on.
    /// </summary>
    public static IHostBuilder CreateBuilder() =>
        new HostBuilder()
            .ConfigureAppConfiguration(config =>
            {
                config.SetBasePath(AppContext.BaseDirectory);
                config.AddJsonFile("appsettings.json", optional: false, reloadOnChange: false);
                InstallationSettings.AddInstallationSettings(config, AppContext.BaseDirectory);
            })
            .ConfigureServices((context, services) => services.AddTinapayanSMSDatabase(context.Configuration));

    /// <summary>The database and the repositories, on <paramref name="configuration"/>'s ConnectionStrings:Default.</summary>
    public static IServiceCollection AddTinapayanSMSDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");

        // A factory, not AddDbContext: screen states outlive any one operation (one set for each page the app's web view
        // loads), so there's no natural request scope to hand a single DbContext to. Each repository call creates and
        // disposes its own short-lived context instead, which also makes concurrent calls from different screens safe.
        services.AddDbContextFactory<TinapayanSMSDbContext>(options => TinapayanSMSDbContext.Configure(options, connectionString));

        services.AddSingleton<IAccessSettingsRepository, AccessSettingsRepository>();
        services.AddSingleton<IPrintSettingsRepository, PrintSettingsRepository>();
        services.AddSingleton<ISalesSettingsRepository, SalesSettingsRepository>();
        services.AddSingleton<ICustomerRepository, CustomerRepository>();
        services.AddSingleton<IProductRepository, ProductRepository>();
        services.AddSingleton<IProductCategoryRepository, ProductCategoryRepository>();
        services.AddSingleton<ISalesOrderRepository, SalesOrderRepository>();
        services.AddSingleton<IProductionCountRepository, ProductionCountRepository>();
        services.AddSingleton(TimeProvider.System);

        return services;
    }

    /// <summary>
    /// What brings the database up to this version (<see cref="IDatabaseUpdater"/>), and the backups it takes first, in
    /// <paramref name="backupsFolder"/>: the app's as it opens, and its --update-database's (<see cref="DatabaseUpdateCommand"/>).
    /// Not in <see cref="AddTinapayanSMSDatabase"/>: the Sales Order API never changes the database.
    /// Backups:ToolsFolder, when set, is the folder holding pg_dump and pg_restore; otherwise they're looked for.
    /// </summary>
    /// <param name="takenRecord">Where each backup taken is recorded, for the weekly proof (the app's view state), or nowhere.</param>
    public static IServiceCollection AddDatabaseUpdates(
        this IServiceCollection services, IConfiguration configuration, string backupsFolder, Func<IServiceProvider, IViewStateStore>? takenRecord = null)
    {
        services.AddSingleton<IDatabaseBackups>(provider => new DatabaseBackups(
            provider.GetRequiredService<IDbContextFactory<TinapayanSMSDbContext>>(),
            backupsFolder,
            configuration["Backups:ToolsFolder"],
            takenRecord: takenRecord?.Invoke(provider)));
        services.AddSingleton<IDatabaseUpdater>(provider => new DatabaseUpdater(
            provider.GetRequiredService<IDbContextFactory<TinapayanSMSDbContext>>(),
            provider.GetRequiredService<IDatabaseBackups>(),
            InstallationSettings.MoveFromOf(configuration)));
        return services;
    }

    /// <summary>
    /// The app's --update-database (the repository's docs/adr/0003, <see cref="DatabaseUpdateCommand"/>) on <paramref name="configuration"/>'s
    /// database: the installed one.
    /// </summary>
    /// <param name="backupsFolder">Where the Before update backup goes: the business's backups folder, or a test's.</param>
    public static async Task<int> UpdateDatabaseAsync(
        IConfiguration configuration, string backupsFolder, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        await using var services = new ServiceCollection()
            .AddTinapayanSMSDatabase(configuration)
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
