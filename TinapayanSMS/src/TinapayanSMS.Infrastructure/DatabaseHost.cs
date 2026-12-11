using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Infrastructure.Repositories;

namespace TinapayanSMS.Infrastructure;

/// <summary>
/// The app's database and every repository, registered the one way: the window's host (TinapayanSMS.Components'
/// ServiceRegistration) and the Sales Order API both call it, as TinapayanRMS's app and servers call theirs.
/// </summary>
public static class DatabaseHost
{
    /// <summary>
    /// A host with the app's configuration (appsettings.json beside the program, then the installation.ini the MSI writes)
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
}
