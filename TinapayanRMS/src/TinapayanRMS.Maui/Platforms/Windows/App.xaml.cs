using System.Text;
using Serilog;
using TinapayanRMS.Components;

namespace TinapayanRMS.Maui.WinUI;

/// <summary>
/// The WinUI application Windows starts, which builds the MAUI app, unless it's open already, or setup started it to bring
/// the database up to date (--update-database).
/// </summary>
public partial class App : MauiWinUIApplication
{
    /// <summary>
    /// What a copy started by another (AppWindowChrome.Restart, opening another database) is given, with the other's process
    /// id: it waits for that one to end before it claims the app, which the other still holds as it ends.
    /// </summary>
    public const string AfterRestartArgument = "--after";

    /// <summary>
    /// How long a restarted copy waits for the one before to end, which stops its backups first (up to 10 seconds) and then
    /// ends at once; past this it claims the app as any start does, and brings the other's window forward if it's still there.
    /// </summary>
    private static readonly TimeSpan RestartWait = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Started by setup to bring the installed database up to this version (--update-database, docs/adr/0023): no window,
    /// no claim on the app, just the update, and then the app ends.
    /// </summary>
    private readonly bool _updatingDatabase = ServiceRegistration.IsDatabaseUpdate(Environment.GetCommandLineArgs());

    public App()
    {
        if (_updatingDatabase)
        {
            return;
        }

        WaitForTheCopyBefore();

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

    /// <summary>
    /// --update-database: what it does said on standard output, which setup reads (a window's app has no console of its own,
    /// so it's written as UTF-8 to whatever setup gave it), then the app ends with the update's exit code. Anything that
    /// stops it is said on standard error, and ends it as a failure. It ends whatever happens, a write to a pipe setup has
    /// closed included: an app with no window left running would hold its folder, and setup waiting on it.
    /// </summary>
    private static async Task UpdateDatabaseThenEndAsync()
    {
        var code = ServiceRegistration.DatabaseUpdateFailed;
        try
        {
            await using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
            await using var error = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true };
            try
            {
                code = await ServiceRegistration.UpdateDatabaseAsync(MauiProgram.InstalledSettings(), output, error, CancellationToken.None);
            }
            catch (Exception unexpected)
            {
                await error.WriteLineAsync($"The update stopped: {unexpected.Message}");
            }
        }
        catch (IOException)
        {
            // Setup stopped reading: what's left to say has nowhere to go, and the exit code still says how it ended.
        }
        finally
        {
            Environment.Exit(code);
        }
    }

    /// <summary>When started by a copy restarting (<see cref="AfterRestartArgument"/>), waits until that copy has ended.</summary>
    private static void WaitForTheCopyBefore()
    {
        var args = Environment.GetCommandLineArgs();
        var at = Array.IndexOf(args, AfterRestartArgument);
        if (at < 0 || at + 1 >= args.Length || !int.TryParse(args[at + 1], System.Globalization.CultureInfo.InvariantCulture, out var id))
        {
            return;
        }

        try
        {
            using var before = System.Diagnostics.Process.GetProcessById(id);
            before.WaitForExit(RestartWait);
        }
        catch (ArgumentException)
        {
            // It has ended already.
        }
    }
}
