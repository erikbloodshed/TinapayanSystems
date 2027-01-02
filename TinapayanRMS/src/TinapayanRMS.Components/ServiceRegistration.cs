using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Postgres;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Workspace;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Presentation.App;
using TinapayanRMS.Presentation.Mms;
using TinapayanRMS.Presentation.PriceSimulator;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Products;
using TinapayanRMS.Presentation.RawMaterials;
using TinapayanRMS.Presentation.Reports;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.SubRecipes;
using TinapayanRMS.Pricing;
using TinapayanRMS.Pricing.Versions;
using TinapayanRMS.UseCases.Access;
using TinapayanRMS.UseCases.Database;
using TinapayanRMS.UseCases.Mms;
using TinapayanRMS.UseCases.PriceSimulator;
using TinapayanRMS.UseCases.Printing;
using TinapayanRMS.UseCases.Products;
using TinapayanRMS.UseCases.QuickFind;
using TinapayanRMS.UseCases.RawMaterials;
using TinapayanRMS.UseCases.Reports;
using TinapayanRMS.UseCases.Settings;
using TinapayanRMS.UseCases.SubRecipes;
using TinapayanRMS.Components.Layout;
using TinapayanRMS.Components.Printing;
using TinapayanRMS.Components.Shared;
using TinapayanRMS.Components.Vim;

namespace TinapayanRMS.Components;

/// <summary>
/// The app's services. The screen states are scoped: in Blazor Hybrid a scope is a page the window's web view loads, so a
/// reload (after a restore) builds every screen afresh. The repositories and services hold nothing but the context
/// factory, so they're singletons. What only the window can do (its file dialogs, its title bar's buttons) the MAUI app
/// adds: IFileDialogs and IAppWindow.
/// </summary>
public static class ServiceRegistration
{
    /// <summary>The app's name, as the server's messages say it.</summary>
    private const string AppName = "TinapayanRMS";

    /// <summary>
    /// The installation.ini setup writes beside the app, with the database's name and the PC it's on, over
    /// appsettings.json (InstallationSettings). Here because the app reaches Infrastructure only through this project.
    /// </summary>
    public static IConfigurationBuilder AddInstallationSettings(this IConfigurationBuilder configuration) =>
        InstallationSettings.AddInstallationSettings(configuration, AppContext.BaseDirectory);

    /// <summary>
    /// The database this Windows user opened in Settings → Databases, kept in <paramref name="choiceFile"/>, over the
    /// installed one (DatabaseChoiceSettings.AddDatabaseChoice). Here because the app reaches Infrastructure only through
    /// this project.
    /// </summary>
    public static IConfigurationBuilder AddDatabaseChoice(this IConfigurationBuilder configuration, string choiceFile) =>
        DatabaseChoiceSettings.AddDatabaseChoice(configuration, choiceFile);

    /// <summary>
    /// Whether the app was started to bring the installed database up to this version, with no window: setup's
    /// --update-database (DatabaseUpdateCommand, docs/adr/0023). Here because the app reaches Infrastructure only through
    /// this project.
    /// </summary>
    public static bool IsDatabaseUpdate(IEnumerable<string> args) => DatabaseUpdateCommand.IsAsked(args);

    /// <summary>
    /// --update-database on the installed database (<paramref name="installedSettings"/>), its Before update backup in the
    /// business's backups folder: what it did, or why it didn't, said to setup, and its exit code returned, whatever happens.
    /// </summary>
    public static Task<int> UpdateDatabaseAsync(Func<IConfiguration> installedSettings) =>
        DatabaseUpdateCommand.RunForSetupAsync((output, error, cancellationToken) =>
            DatabaseHost.UpdateDatabaseAsync(installedSettings(), DatabaseBackups.DefaultFolder, output, error, cancellationToken));

    /// <param name="viewStateFile">
    /// The file the screens' conveniences are kept in for the Windows user (the lists' open folders, the Vim keys, the
    /// reports' columns, the backups' second folder).
    /// </param>
    public static IServiceCollection AddTinapayanRMS(this IServiceCollection services, IConfiguration configuration, string viewStateFile)
    {
        services.AddTinapayanRMSDatabase(configuration);
        services.AddSingleton<IProductCloner, ProductCloner>();
        services.AddSingleton<ICostRecalculator, CostRecalculator>();
        // The database made ready for this version as the app opens, once, before the sign-in panel reads it: a backup and
        // the updates it lacks. The backups' own folder is kept for the Windows user using the app
        // (DatabaseBackups.DefaultFolder, BackupFolder), and each backup the app takes is recorded in this user's view
        // state, which the weekly proof only restores from (TakenBackups).
        services.AddDatabaseUpdates(configuration, DatabaseBackups.DefaultFolder, provider => provider.GetRequiredService<IViewStateStore>());
        // Which database this Windows user opened (Settings → Databases), kept in the file MauiProgram named; the installed
        // one, the Recipe API's, as the connection string had it before the choice. A host that keeps no choice (the tests,
        // the benchmarks) has no file, and the open database counts as the installed one.
        var openDatabase = InstallationSettings.DatabaseOf(configuration);
        services.AddSingleton<IDatabaseChoice>(new DatabaseChoiceFile(
            configuration[DatabaseChoiceSettings.ChoiceFileKey],
            configuration[DatabaseChoiceSettings.InstalledDatabaseKey] ?? openDatabase,
            openDatabase));
        services.AddSingleton<DatabaseReadiness>();
        AddServerAccount(services, configuration);
        services.AddSingleton<SavedProductReader>();
        services.AddSingleton<ProductVersionRecorder>();
        services.AddSingleton<VersionedSaves>();

        // The use cases (docs/adr/0002), what the screens do with the records, over the repositories registered above.
        AddUseCases(services);

        // One store for the process, so its lock covers every page the web view loads.
        services.AddSingleton<IViewStateStore>(new JsonViewStateStore(viewStateFile));

        services.AddSingleton(Log.Logger);
        services.AddSingleton<IValidator<UnitOfMeasure>, UnitOfMeasureValidator>();
        services.AddSingleton<IValidator<RawMaterialCategory>, RawMaterialCategoryValidator>();
        services.AddSingleton<IValidator<ProductCategory>, ProductCategoryValidator>();
        services.AddSingleton<IValidator<ProductTag>, ProductTagValidator>();
        services.AddSingleton<IValidator<RawMaterial>, RawMaterialValidator>();
        services.AddSingleton<IValidator<SubRecipeRole>, SubRecipeRoleValidator>();
        services.AddSingleton<IValidator<SubRecipe>, SubRecipeValidator>();
        services.AddSingleton<IValidator<Product>, ProductValidator>();
        services.AddSingleton<IValidator<CostingParameters>, CostingParametersValidator>();
        services.AddSingleton<IValidator<RawMaterialBrandPrice>, RawMaterialBrandPriceValidator>();

        services.AddScoped<MainWindowState>();
        services.AddScoped<HomeState>();
        services.AddScoped<RawMaterialsState>();
        services.AddScoped<SubRecipesState>();
        services.AddScoped<ProductsState>();
        AddMenuAndTabs(services);
        services.AddScoped<ReportsState>();
        services.AddScoped<QuickFindState>();
        services.AddScoped<PriceSimulatorState>();
        services.AddScoped<PrintDialogState>();
        services.AddScoped<PrintPage>();
        services.AddScoped<PrintIncludes>();
        services.AddScoped<UnitsOfMeasureState>();
        services.AddScoped<RawMaterialCategoriesState>();
        services.AddScoped<ProductCategoriesState>();
        services.AddScoped<ProductTagsState>();
        services.AddScoped<SubRecipeRolesState>();
        services.AddScoped<CostingDefaultsState>();
        services.AddScoped<MonthlyCostsState>();
        services.AddScoped<SecurityState>();
        services.AddScoped<PrintingState>();
        services.AddScoped<CompanyState>();

        // Whether the window is locked, one for the process, so the page loading again after a restore keeps it; the
        // sign-in panel's state is the page's.
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new AppLock(TimeProvider.System));
        services.AddScoped<SignInState>();

        AddMms(services);

        // The Vim keys, for this page: ticking the box in Settings → Keyboard turns them on or off at once.
        services.AddScoped(provider => new KeyboardState(
            provider.GetRequiredService<IViewStateStore>(), provider.GetRequiredService<VimKeysState>().Set));

        AddDataSafety(services);

        // Started by the MAUI app once it's built, as a web host starts its hosted services.
        services.AddHostedService<StartupTasks>();

        services.AddSharedComponents<VimKeysState>(AppName, "A product, sub-recipe or raw material has changes you have not saved.");
        services.AddScoped<ScreenLinks>();
        services.AddScoped<PrintPreviews>();
        services.AddSettingsDialog(Pages.Settings.SettingsPages.All);
        AddAbout(services, configuration, viewStateFile);

        // The web view's own print dialog.
        services.AddScoped<IPagePrinter, WebViewPagePrinter>();

        return services;
    }

    /// <summary>
    /// The Menu, and the window's tabs (the repository's docs/adr/0020-one-way-around-the-apps.md), with the screens whose
    /// forms they hold, which the window asks about as it closes. Apart from AddTinapayanRMS, which is at what CA1506 allows.
    /// </summary>
    private static void AddMenuAndTabs(IServiceCollection services)
    {
        services.AddWorkspace(MenuModules.All);
        services.AddRecordView<RawMaterialsState, RawMaterialForm, SavedVersionCheck>("raw-materials");
        services.AddRecordView<SubRecipesState, SubRecipeForm, SavedVersionCheck>("sub-recipes");
        services.AddRecordView<ProductsState, ProductForm, SavedVersionCheck>("products");
    }

    /// <summary>The data's safety: the day's backup, and Settings' Backups, Reset Database and Databases pages.</summary>
    private static void AddDataSafety(IServiceCollection services)
    {
        // The day's automatic backup and its copy to a second folder, checked every hour (StartupTasks). The second folder
        // and the last problems are kept in the view state.
        services.AddSingleton(provider => (IDailyBackups)provider.GetRequiredService<IBackupLibrary>());
        services.AddAutomaticBackups<IDailyBackups>(DatabaseBackupsState.Words);
        services.AddScoped(provider => new DatabaseBackupsState(
            provider.GetRequiredService<IBackupLibrary>(),
            message => provider.GetRequiredService<AppStatus>().AnnounceRestore(message),
            provider.GetRequiredService<Serilog.ILogger>(),
            provider.GetRequiredService<AutomaticBackups>(),
            provider.GetRequiredService<IDatabaseLibrary>(),
            name => provider.GetRequiredService<DatabaseSwitch>().OpenAsync(name)));
        // A backup or restore running there keeps the window open (UnsavedChangesGuard): closing ends the process.
        services.AddScoped<IBusyWork>(provider => provider.GetRequiredService<DatabaseBackupsState>());

        // Settings → Reset Database, which restarts the app as a restore does, and keeps the window open while it runs.
        services.AddScoped(provider => new StartOverState(
            provider.GetRequiredService<IBackupLibrary>(),
            message => provider.GetRequiredService<AppStatus>().AnnounceRestore(message),
            provider.GetRequiredService<Serilog.ILogger>()));
        services.AddScoped<IBusyWork>(provider => provider.GetRequiredService<StartOverState>());

        // Settings → Databases, and the sign-in panel's list: opening one starts the app again on it (DatabaseSwitch).
        services.AddScoped<DatabaseSwitch>();
        services.AddScoped(provider => new DatabasesState(
            provider.GetRequiredService<IDatabaseLibrary>(),
            name => provider.GetRequiredService<DatabaseSwitch>().OpenAsync(name),
            provider.GetRequiredService<Serilog.ILogger>()));
        // A database being made keeps the window open, as a backup does.
        services.AddScoped<IBusyWork>(provider => provider.GetRequiredService<DatabasesState>());
    }

    /// <summary>
    /// Settings' About (the repository's docs/adr/0011-about.md): the app, the database it has open, and the other apps it asks. Apart from
    /// AddTinapayanRMS, so the composition root's coupling stays within what CA1506 allows.
    /// </summary>
    private static void AddAbout(IServiceCollection services, IConfiguration configuration, string viewStateFile)
    {
        services.AddAbout(viewStateFile);
        services.AddSingleton<IAboutPart>(new DatabaseAbout(
            new DatabaseInfo(
                configuration.GetConnectionString("Default") ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value."),
                TinapayanRMSDbContext.Section),
            DatabaseBackups.DefaultFolder));
        services.AddSingleton<IAboutPart, OtherAppsAbout>();
    }

    /// <summary>
    /// Raw-material prices from TinapayanMMS (docs/adr/0029): the use case over its server, and the screens' parts. Apart from
    /// AddTinapayanRMS, which is at what CA1506 allows.
    /// </summary>
    private static void AddMms(IServiceCollection services)
    {
        services.AddSingleton<IMmsPrices, MmsPrices>();
        services.AddScoped<MmsMatchState>();
        services.AddScoped<MmsPricesState>();
        services.AddScoped<MmsServerState>();
    }

    /// <summary>
    /// The app's account on PostgreSQL, set up from the sign-in panel the first time the app opens on a new PC, on the
    /// server and role the connection string names. Apart from AddTinapayanRMS, which is at what CA1506 allows.
    /// </summary>
    private static void AddServerAccount(IServiceCollection services, IConfiguration configuration) =>
        services.AddSingleton<IServerAccount>(new ServerAccount(configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value."), AppName));

    /// <summary>
    /// The use cases (docs/adr/0002), a screen's at a time as each moves to them: its queries and editors, over the
    /// repositories and services AddTinapayanRMS registers. Apart from it, so the composition root's coupling stays within
    /// what CA1506 allows as screens move.
    /// </summary>
    private static void AddUseCases(IServiceCollection services)
    {
        services.AddSingleton<SharedRecipeImpact>();
        services.AddSingleton<ISubRecipeQueries, SubRecipeQueries>();
        services.AddSingleton<ISubRecipeEditor>(provider => new SubRecipeEditor(
            provider.GetRequiredService<ISubRecipeRepository>(),
            provider.GetRequiredService<IValidator<SubRecipe>>(),
            provider.GetRequiredService<VersionedSaves>(),
            provider.GetRequiredService<SharedRecipeImpact>()));
        services.AddSingleton<ISubRecipeRoleEditor, SubRecipeRoleEditor>();
        services.AddSingleton<MaterialCostShares>();
        services.AddSingleton<IRawMaterialQueries>(provider => new RawMaterialQueries(
            provider.GetRequiredService<IUnitOfWork>(),
            provider.GetRequiredService<IRawMaterialRepository>(),
            provider.GetRequiredService<IRawMaterialPriceHistoryRepository>(),
            provider.GetRequiredService<IRawMaterialBrandPriceRepository>(),
            provider.GetRequiredService<IIngredientBomLineRepository>(),
            provider.GetRequiredService<ISubRecipeRepository>(),
            provider.GetRequiredService<ISubRecipeLineRepository>(),
            provider.GetRequiredService<IRawMaterialCategoryRepository>(),
            provider.GetRequiredService<IUnitOfMeasureRepository>(),
            provider.GetRequiredService<ICostingDefaultsRepository>(),
            provider.GetRequiredService<MaterialCostShares>()));
        services.AddSingleton<IRawMaterialEditor, RawMaterialEditor>();
        services.AddSingleton<IRawMaterialCategoryEditor, RawMaterialCategoryEditor>();
        services.AddSingleton<IProductQueries, ProductQueries>();
        services.AddSingleton<IProductEditor, ProductEditor>();
        services.AddSingleton<IProductListEditor, ProductListEditor>();
        services.AddSingleton<IProductCategoryEditor, ProductCategoryEditor>();
        services.AddSingleton<IProductTagEditor, ProductTagEditor>();
        services.AddSingleton<ILookupTableEditor<UnitOfMeasure>, UnitOfMeasureEditor>();
        services.AddSingleton<ICostingDefaultsEditor, CostingDefaultsEditor>();
        services.AddSingleton<ILookupTableEditor<MonthlyCost>, MonthlyCostEditor>();
        services.AddSingleton<IPrintSettingsEditor, PrintSettingsEditor>();
        services.AddSingleton<IAccessSettingsEditor, AccessSettingsEditor>();
        services.AddSingleton<IBackupLibrary, BackupLibrary>();
        services.AddSingleton<IDatabaseUpdates, DatabaseUpdates>();
        services.AddSingleton<IServerSetup>(provider => new ServerSetup(provider.GetRequiredService<IServerAccount>(), AppName));
        services.AddSingleton<IDatabaseLibrary, DatabaseLibrary>();
        services.AddSingleton<IQuickFindQueries, QuickFindQueries>();
        services.AddSingleton<IReportQueries, ReportQueries>();
        services.AddSingleton<IPriceSimulatorQueries, PriceSimulatorQueries>();
        services.AddSingleton<IPriceScenarioEditor, PriceScenarioEditor>();
        services.AddSingleton<IPrintQueries, PrintQueries>();
    }
}
