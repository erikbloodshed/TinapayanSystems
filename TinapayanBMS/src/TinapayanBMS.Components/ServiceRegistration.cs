using Serilog;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Infrastructure;
using TinapayanBMS.Infrastructure.Services;
using TinapayanBMS.Presentation.App;
using TinapayanBMS.Presentation.Settings;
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
    /// <summary>
    /// The installation.ini the MSI writes beside the app, with the database's name and server its Database page asked
    /// for, over appsettings.json (InstallationSettings). Here because the app reaches Infrastructure only through this
    /// project.
    /// </summary>
    public static IConfigurationBuilder AddInstallationSettings(this IConfigurationBuilder configuration) =>
        InstallationSettings.AddInstallationSettings(configuration, AppContext.BaseDirectory);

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
        services.AddSingleton<IViewStateStore>(_ =>
        {
            var viewState = new JsonViewStateStore(viewStateFile);
            if (legacySettingsFile is not null)
            {
                ViewStateSeed.Seed(viewState, legacySettingsFile);
            }

            return viewState;
        });
        services.AddSingleton(Log.Logger);
        services.AddSingleton<SyncState>();

        services.AddScoped<MainWindowState>();
        services.AddScoped<RecipeApiState>();

        // The Vim keys, one for each page: their on or off, the screen on show, and what the command line runs on it.
        // Ticking Settings → Keyboard's box turns them on in the running app as well as keeping the choice.
        services.AddScoped<VimKeysState>();
        services.AddScoped(provider => new KeyboardState(
            provider.GetRequiredService<IViewStateStore>(), provider.GetRequiredService<VimKeysState>().Set));

        // What the whole app is told (the database's banner), whichever page shows it.
        services.AddSingleton<AppStatus>();

        // Started by the MAUI app once it's built, as a web host starts its hosted services.
        services.AddHostedService<StartupTasks>();

        // The page's hosts: its toasts, its questions, its screens' reloads and the window's close question.
        services.AddScoped<Notices>();
        services.AddScoped<Confirmations>();
        services.AddScoped<Prompts>();
        services.AddScoped<ScreenReloads>();
        services.AddScoped<UnsavedChangesGuard>();
        services.AddScoped<IPagePrinter, WebViewPagePrinter>();
        return services;
    }
}
