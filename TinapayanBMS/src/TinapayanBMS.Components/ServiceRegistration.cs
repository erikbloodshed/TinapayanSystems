using Serilog;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Postgres;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Components.App;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Infrastructure;
using TinapayanBMS.Infrastructure.Services;
using TinapayanBMS.Presentation.App;
using TinapayanBMS.Presentation.Batches;
using TinapayanBMS.Presentation.BatchSheets;
using TinapayanBMS.Presentation.DailyChecks;
using TinapayanBMS.Presentation.Stock;
using TinapayanBMS.Presentation.Groups;
using TinapayanBMS.Presentation.Mixes;
using TinapayanBMS.Presentation.Orders;
using TinapayanBMS.Presentation.Packs;
using TinapayanBMS.Presentation.Plan;
using TinapayanBMS.Presentation.Prepare;
using TinapayanBMS.Presentation.Products;
using TinapayanBMS.Components.Printing;
using TinapayanBMS.Presentation.Printing;
using TinapayanBMS.Presentation.Settings;
using TinapayanBMS.Presentation.StandingOrders;
using TinapayanBMS.Components.Shared;
using TinapayanBMS.Components.Vim;

namespace TinapayanBMS.Components;

/// <summary>
/// The app's services. The screen states are scoped: in Blazor Hybrid a scope is a page the window's web view loads, so a
/// reload builds every screen afresh. The repositories and services hold nothing but the context factory, so they're
/// singletons, and so is the sync, which every page's title bar shows. What only the window can do (its file dialogs, its
/// title bar's buttons) the MAUI app adds: IFileDialogs and IAppWindow. As TinapayanRMS's.
/// </summary>
public static class ServiceRegistration
{
    /// <summary>The app's name, as the server's messages say it.</summary>
    private const string AppName = "TinapayanBMS";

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

    /// <summary>The WPF app's settings.json for this Windows user, which the view state takes its first values from (ViewStateSeed).</summary>
    public static string WpfAppSettingsFile => ViewStateSeed.LegacySettingsFile;

    /// <param name="viewStateFile">
    /// The file the screens' conveniences are kept in for the Windows user (where the Recipe API is, the Vim keys).
    /// </param>
    /// <param name="legacySettingsFile">
    /// The WPF app's settings.json, whose values the view state takes once (ViewStateSeed): the window's, never a test's.
    /// </param>
    public static IServiceCollection AddTinapayanBMS(
        this IServiceCollection services, IConfiguration configuration, string viewStateFile, string? legacySettingsFile = null)
    {
        services.AddTinapayanBMSDatabase(configuration);

        // The database made ready for this version as the app opens, once, before the sign-in panel reads it and before the
        // first sync writes the copy: a backup, and the updates it lacks. The backups' own folder is kept for the Windows
        // user using the app (DatabaseBackups.DefaultFolder, BackupFolder), and each backup the app takes is recorded in this
        // user's view state, which the weekly proof only restores from (TakenBackups).
        services.AddDatabaseUpdates(configuration, DatabaseBackups.DefaultFolder, provider => provider.GetRequiredService<IViewStateStore>());
        services.AddSingleton<DatabaseReadiness>();
        services.AddSingleton<IServerAccount>(new ServerAccount(configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value."), AppName));
        services.AddSingleton<IServerSetup>(provider => new ServerSetup(provider.GetRequiredService<IServerAccount>(), AppName));

        services.AddSingleton<IViewStateStore>(_ =>
        {
            var viewState = new JsonViewStateStore(viewStateFile);
            if (legacySettingsFile is not null)
            {
                ViewStateSeed.Seed(viewState, legacySettingsFile);
            }

            return viewState;
        });
        services.AddSingleton<IKeptPlanTable, KeptPlanTable>();
        services.AddSingleton(Log.Logger);
        services.AddSingleton<SyncState>();

        services.AddScoped<MainWindowState>();
        services.AddScoped<RecipeApiState>();
        services.AddScoped<SalesOrderApiState>();
        services.AddScoped<MmsServerState>();
        services.AddScoped<SecurityState>();
        services.AddScoped<QuickFindState>();

        // The record views, and their open forms, every tab's, which the window asks about as it closes (UnsavedChangesGuard).
        services.AddScoped<GroupsState>();
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<GroupsState>());
        services.AddScoped<MixesState>();
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<MixesState>());
        services.AddScoped<OrdersState>();
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<OrdersState>());
        services.AddScoped<StandingOrdersState>();
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<StandingOrdersState>());
        services.AddScoped<ProductsState>();
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<ProductsState>());
        services.AddScoped<PacksState>();
        services.AddScoped<BatchSheetsState>();
        services.AddScoped<BatchesState>();
        services.AddScoped<SavedBatchesState>();
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<SavedBatchesState>());
        services.AddScoped<DailyChecksState>();
        services.AddScoped<StockState>();
        services.AddScoped<RequirementsState>();
        services.AddScoped<AdjustmentsState>();
        services.AddScoped<RequisitionsState>();
        services.AddScoped<UsageState>();
        services.AddScoped<PrepareState>();
        services.AddScoped<PlanState>();
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<PlanState>());
        services.AddScoped<PrintPage>();
        services.AddScoped<PrintingState>();
        services.AddScoped<OrderSettingsState>();
        services.AddScoped<StaffSettingsState>();
        services.AddScoped<PrintPreviews>();
        services.AddScoped<ScreenLinks>();

        // Whether the window is locked, one for the process, so the page loading again after a restore keeps it; the
        // sign-in panel's state is the page's.
        services.AddSingleton(new AppLock(TimeProvider.System));
        services.AddScoped<SignInState>();

        // The Vim keys, one for each page: their on or off, the screen on show, and what the command line runs on it.
        // Ticking Settings → Keyboard's box turns them on in the running app as well as keeping the choice.
        services.AddScoped(provider => new KeyboardState(
            provider.GetRequiredService<IViewStateStore>(), provider.GetRequiredService<VimKeysState>().Set));

        services.AddBackups();

        // Started by the MAUI app once it's built, as a web host starts its hosted services.
        services.AddHostedService<StartupTasks>();

        // The page's hosts: its toasts, its questions, its screens' reloads and the window's close question.
        services.AddSharedComponents<VimKeysState>(AppName, "A plan, group or mix has changes you have not saved.");
        services.AddScreenReloads<ScreenReloads>();
        services.AddScoped<IPagePrinter, WebViewPagePrinter>();
        AddAbout(services, configuration, viewStateFile);
        return services;
    }

    private static void AddBackups(this IServiceCollection services)
    {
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
    }

    /// <summary>
    /// Settings' About (the repository's docs/adr/0011-about.md): the app, the database it has open, and the other apps it asks. Apart from
    /// AddTinapayanBMS, so the composition root's coupling stays within what CA1506 allows.
    /// </summary>
    private static void AddAbout(IServiceCollection services, IConfiguration configuration, string viewStateFile)
    {
        services.AddAbout(viewStateFile);
        services.AddSingleton<IAboutPart>(new DatabaseAbout(
            new DatabaseInfo(
                configuration.GetConnectionString("Default") ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value."),
                TinapayanBMSDbContext.Section),
            DatabaseBackups.DefaultFolder));
        services.AddSingleton<IAboutPart, OtherAppsAbout>();
    }
}
