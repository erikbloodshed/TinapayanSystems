using Serilog;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Postgres;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Components.App;
using TinapayanSMS.Infrastructure;
using TinapayanSMS.Infrastructure.Services;
using TinapayanSMS.Presentation.App;
using TinapayanSMS.Presentation.Customers;
using TinapayanSMS.Presentation.Products;
using TinapayanSMS.Presentation.Reports;
using TinapayanSMS.Presentation.SalesOrders;
using TinapayanSMS.Components.Printing;
using TinapayanSMS.Presentation.Printing;
using TinapayanSMS.Presentation.Settings;
using TinapayanSMS.Components.Shared;
using TinapayanSMS.Components.Vim;

namespace TinapayanSMS.Components;

/// <summary>
/// The app's services. The screen states are scoped: in Blazor Hybrid a scope is a page the window's web view loads, so a
/// reload builds every screen afresh. The repositories and services hold nothing but the context factory, so they're
/// singletons. What only the window can do (its file dialogs, its
/// title bar's buttons) the MAUI app adds: IFileDialogs and IAppWindow. As TinapayanRMS's.
/// </summary>
public static class ServiceRegistration
{
    /// <summary>The app's name, as the server's messages say it.</summary>
    private const string AppName = "TinapayanSMS";

    /// <summary>
    /// The installation.ini setup writes beside the app, with the database's name and the PC it's on, over
    /// appsettings.json (InstallationSettings). Here because the app reaches Infrastructure only through this
    /// project.
    /// </summary>
    public static IConfigurationBuilder AddInstallationSettings(this IConfigurationBuilder configuration) =>
        InstallationSettings.AddInstallationSettings(configuration, AppContext.BaseDirectory);

    /// <summary>
    /// Whether the app was started to bring the installed database up to this version, with no window: setup's
    /// --update-database (DatabaseUpdateCommand). Here because the app reaches Infrastructure only through this project.
    /// </summary>
    public static bool IsDatabaseUpdate(IEnumerable<string> args) => DatabaseUpdateCommand.IsAsked(args);

    /// <summary>
    /// --update-database on the installed database (<paramref name="installedSettings"/>), its Before update backup in the
    /// business's backups folder: what it did, or why it didn't, said to setup, and its exit code returned, whatever happens.
    /// </summary>
    public static Task<int> UpdateDatabaseAsync(Func<IConfiguration> installedSettings) =>
        DatabaseUpdateCommand.RunForSetupAsync((output, error, cancellationToken) =>
            DatabaseHost.UpdateDatabaseAsync(installedSettings(), DatabaseBackups.DefaultFolder, output, error, cancellationToken));

    /// <param name="viewStateFile">The file the screens' conveniences are kept in for the Windows user (the Vim keys, the backups' second folder).</param>
    public static IServiceCollection AddTinapayanSMS(this IServiceCollection services, IConfiguration configuration, string viewStateFile)
    {
        services.AddTinapayanSMSDatabase(configuration);

        // The database made ready for this version as the app opens, once, before the sign-in panel reads it and before the
        // first screen reads it: a backup, and the updates it lacks. The backups' own folder is kept for the Windows
        // user using the app (DatabaseBackups.DefaultFolder, BackupFolder), and each backup the app takes is recorded in this
        // user's view state, which the weekly proof only restores from (TakenBackups).
        services.AddDatabaseUpdates(configuration, DatabaseBackups.DefaultFolder, provider => provider.GetRequiredService<IViewStateStore>());
        services.AddSingleton<DatabaseReadiness>();
        services.AddSingleton<IServerAccount>(new ServerAccount(configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value."), AppName));
        services.AddSingleton<IServerSetup>(provider => new ServerSetup(provider.GetRequiredService<IServerAccount>(), AppName));

        services.AddSingleton<IViewStateStore>(_ => new JsonViewStateStore(viewStateFile));
        services.AddSingleton(Log.Logger);

        services.AddScoped<MainWindowState>();
        services.AddScoped<SecurityState>();
        services.AddScoped<QuickFindState>();

        // The record views, and their open forms, every tab's, which the window asks about as it closes (UnsavedChangesGuard).
        services.AddScoped<SalesOrdersState>();
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<SalesOrdersState>());
        services.AddScoped<CustomersState>();
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<CustomersState>());
        services.AddScoped<ProductsState>();
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<ProductsState>());
        services.AddScoped<ReportsState>();
        services.AddScoped<PrintPage>();
        services.AddScoped<PrintingState>();
        services.AddScoped<SalesSettingsState>();
        services.AddScoped<ProductCategoriesState>();
        services.AddScoped<PrintPreviews>();
        services.AddSettingsDialog(Pages.Settings.SettingsPages.All);
        services.AddScoped<ScreenLinks>();

        // Whether the window is locked, one for the process, so the page loading again after a restore keeps it; the
        // sign-in panel's state is the page's.
        services.AddSingleton(new AppLock(TimeProvider.System));
        services.AddScoped<SignInState>();

        // The Vim keys, one for each page: their on or off, the screen on show, and what the command line runs on it.
        // Ticking Settings → Keyboard's box turns them on in the running app as well as keeping the choice.
        services.AddScoped(provider => new KeyboardState(
            provider.GetRequiredService<IViewStateStore>(), provider.GetRequiredService<VimKeysState>().Set));

        // The day's automatic backup and its copy to a second folder, checked every hour (StartupTasks). The second folder
        // and the last problems are kept in the view state.
        services.AddAutomaticBackups<IDatabaseBackups>(DatabaseBackupsState.Words);
        services.AddScoped(provider => new DatabaseBackupsState(
            provider.GetRequiredService<IDatabaseBackups>(),
            message => provider.GetRequiredService<AppStatus>().AnnounceRestore(message),
            provider.GetRequiredService<Serilog.ILogger>(),
            provider.GetRequiredService<AutomaticBackups>()));
        // A backup or restore running there keeps the window open (UnsavedChangesGuard): closing ends the process.
        services.AddScoped<IBusyWork>(provider => provider.GetRequiredService<DatabaseBackupsState>());

        // Started by the MAUI app once it's built, as a web host starts its hosted services.
        services.AddHostedService<StartupTasks>();

        // The page's hosts: its toasts, its questions, its screens' reloads and the window's close question.
        services.AddSharedComponents<VimKeysState>(AppName, "An order, customer or product has changes you have not saved.");
        services.AddScoped<IPagePrinter, WebViewPagePrinter>();
        AddAbout(services, configuration, viewStateFile);
        return services;
    }

    /// <summary>
    /// Settings' About (the repository's docs/adr/0011-about.md): the app, the database it has open. Apart from
    /// AddTinapayanSMS, so the composition root's coupling stays within what CA1506 allows.
    /// </summary>
    private static void AddAbout(IServiceCollection services, IConfiguration configuration, string viewStateFile)
    {
        services.AddAbout(viewStateFile);
        services.AddSingleton<IAboutPart>(new DatabaseAbout(
            new DatabaseInfo(
                configuration.GetConnectionString("Default") ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value."),
                TinapayanSMSDbContext.Section),
            DatabaseBackups.DefaultFolder));
    }
}
