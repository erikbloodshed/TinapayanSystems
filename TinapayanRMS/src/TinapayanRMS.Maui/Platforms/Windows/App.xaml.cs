using Serilog;

namespace TinapayanRMS.Maui.WinUI;

/// <summary>The WinUI application Windows starts, which builds the MAUI app, unless it's open already.</summary>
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

    public App()
    {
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
