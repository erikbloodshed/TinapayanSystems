using Serilog;
using TinapayanSMS.Components;

namespace TinapayanSMS.Maui.WinUI;

/// <summary>
/// The WinUI application Windows starts, which builds the MAUI app, unless it's open already, or setup started it to bring
/// the database up to date (--update-database).
/// </summary>
public partial class App : MauiWinUIApplication
{
    /// <summary>
    /// Started by setup to bring the installed database up to this version (--update-database, the repository's
    /// docs/adr/0003): no window, no claim on the app, just the update, and then the app ends.
    /// </summary>
    private readonly bool _updatingDatabase = ServiceRegistration.IsDatabaseUpdate(Environment.GetCommandLineArgs());

    public App()
    {
        if (_updatingDatabase)
        {
            return;
        }

        // Started again, it brings the window that's open forward instead; or another sign-in has it open, which it has
        // said.
        if (!SingleInstance.Claim())
        {
            Environment.Exit(0);
        }

        InitializeComponent();

        // An exception on the window's own thread that nothing caught: WinUI ends the app, and MAUI logs nothing of it.
        // Logged, and left unhandled, since what was running is in a state nothing planned for.
        UnhandledException += (_, e) =>
        {
            Log.Fatal(e.Exception, "An exception nothing caught on the window's thread, and the app is ending: {Message}", e.Message);
            Log.CloseAndFlush();
        };
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    /// <summary>The MAUI app and its window, but for setup's --update-database, which runs instead.</summary>
    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        if (_updatingDatabase)
        {
            _ = UpdateDatabaseThenEndAsync();
            return;
        }

        base.OnLaunched(args);
    }

    /// <summary>--update-database, then the app ends with its exit code: what it does, or why it can't, is said to setup.</summary>
    private static async Task UpdateDatabaseThenEndAsync() =>
        Environment.Exit(await ServiceRegistration.UpdateDatabaseAsync(MauiProgram.InstalledSettings));
}
