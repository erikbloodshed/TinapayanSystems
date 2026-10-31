using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ReactiveUI;
using Serilog;
using Syncfusion.Licensing;
using Syncfusion.SfSkinManager;
using Syncfusion.Themes.Windows11Light.WPF;
using Syncfusion.Windows.Controls.Input;
using Syncfusion.Windows.Shared;
using Syncfusion.Windows.Tools.Controls;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.Infrastructure;
using TinapayanPreweigh.UI.ViewModels;
using TinapayanPreweigh.UI.Views;
using TinapayanPreweigh.UI.Vim;

namespace TinapayanPreweigh.UI;

/// <summary>
/// Starts the app as TinapayanRMS starts: the log, the Syncfusion licence, the theme and the control defaults that make
/// the theme's boxes line up, then the host and the main window. A failure nothing else caught is logged and shown, and
/// the app carries on (UnhandledErrorGuard says when it shouldn't).
/// </summary>
public sealed partial class App : Application
{
    /// <summary>The height of every text box and button, in device-independent pixels.</summary>
    private const double ControlHeight = 24;

    private IHost? _host;

    private readonly UnhandledErrorGuard _errorGuard = new();

    // Set while an unhandled exception's message is up, so another arriving meanwhile is only logged.
    private bool _isShowingError;

    static App()
    {
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                Path.Combine(AppContext.BaseDirectory, "logs", "tinapayanpreweigh-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 31,
                formatProvider: CultureInfo.InvariantCulture)
            .CreateLogger();

        try
        {
            // The build compiles the key in (see the UI project), so an installed app needs no environment variable.
            var licenseKey = typeof(App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                    .FirstOrDefault(a => a.Key == "SyncfusionLicenseKey")?.Value
                ?? Environment.GetEnvironmentVariable("SYNCFUSION_LICENSE_KEY")
                ?? throw new InvalidOperationException(
                    "No Syncfusion licence key: it wasn't built into the app, and SYNCFUSION_LICENSE_KEY isn't set.");

            SyncfusionLicenseProvider.RegisterLicense(licenseKey);
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Startup failed before the main window could be created");
            throw;
        }

        // The Windows11Light theme's SfTextBoxExt leaves its text at the top of the box; every box's text is centred.
        Control.VerticalContentAlignmentProperty.OverrideMetadata(
            typeof(SfTextBoxExt), new FrameworkPropertyMetadata(VerticalAlignment.Center));

        // Every text box and button is 24px tall, as in TinapayanRMS. A Height set in XAML still wins.
        foreach (var type in new[] { typeof(SfTextBoxExt), typeof(DoubleTextBox), typeof(IntegerTextBox), typeof(ButtonAdv) })
        {
            FrameworkElement.HeightProperty.OverrideMetadata(type, new FrameworkPropertyMetadata(ControlHeight));
        }

        EventManager.RegisterClassHandler(typeof(EditorBase), FrameworkElement.LoadedEvent, new RoutedEventHandler(AlignNumberRight));

        // The Vim keys, on every window; they do nothing until turned on (OnStartup, Settings).
        VimKeys.Register();
    }

    /// <summary>Right-aligns every number box's text, as figures line up in a column and as the grids show them.</summary>
    private static void AlignNumberRight(object sender, RoutedEventArgs e)
    {
        var box = (EditorBase)sender;

        if (box.ReadLocalValue(TextBox.TextAlignmentProperty) == DependencyProperty.UnsetValue)
        {
            box.TextAlignment = TextAlignment.Right;
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        // The theme's accent recoloured to Latte Sky, with text on it in Sky's Ink. ApplyThemeAsDefaultStyle stays off,
        // as in TinapayanRMS: it would restyle every window as Syncfusion's own chrome.
        SfSkinManager.RegisterThemeSettings(
            "Windows11Light",
            ThemeSettings(new SolidColorBrush((Color)Resources["LatteSkyColor"]), new SolidColorBrush((Color)Resources["LatteSkyInkColor"])));

        _host = CompositionRoot.CreateHostBuilder(e.Args).Build();
        _host.Start();

        VimKeys.State.IsEnabled = _host.Services.GetRequiredService<ISettingsStore>().LoadVimKeys();

        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        SfSkinManager.SetTheme(mainWindow, new Theme("Windows11Light"));
        mainWindow.Show();

        _ = WarnOfPendingMigrationsAsync(_host.Services.GetRequiredService<IDbContextFactory<TinapayanPreweighDbContext>>());
    }

    /// <summary>
    /// Says so when the database is behind this version of the app, which would otherwise show as every screen failing,
    /// one error at a time. Read off the UI thread once the window shows; a database that can't be reached is left to the
    /// screens, which say so themselves.
    /// </summary>
    private async Task WarnOfPendingMigrationsAsync(IDbContextFactory<TinapayanPreweighDbContext> dbContextFactory)
    {
        IReadOnlyList<string> pending;
        try
        {
            pending = await Task.Run(async () =>
            {
                await using var dbContext = await dbContextFactory.CreateDbContextAsync();
                return (IReadOnlyList<string>)[.. await dbContext.Database.GetPendingMigrationsAsync()];
            });
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Couldn't check the database for migrations not applied yet");
            return;
        }

        if (pending.Count == 0)
        {
            return;
        }

        Log.Warning("The database is missing {Count} migrations: {Migrations}", pending.Count, pending);
        ShowError(
            $"The database is out of date for this version of TinapayanPreweigh: {pending.Count} "
            + $"{(pending.Count == 1 ? "update hasn't" : "updates haven't")} been applied to it, so some screens won't work."
            + Environment.NewLine + Environment.NewLine
            + "Close the app and apply them (dotnet ef database update), then open it again.",
            MessageBoxImage.Warning);
    }

    /// <summary>The app's Windows11Light settings: its accent, and TinapayanRMS's text sizes.</summary>
    public static Windows11LightThemeSettings ThemeSettings(Brush primaryBackground, Brush primaryForeground) => new()
    {
        PrimaryBackground = primaryBackground,
        PrimaryForeground = primaryForeground,
        HeaderFontSize = 18,
        SubHeaderFontSize = 16,
        TitleFontSize = 16,
        SubTitleFontSize = 14,
        BodyFontSize = 14,
        BodyAltFontSize = 12,
    };

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        Log.CloseAndFlush();
        base.OnExit(e);
    }

    /// <summary>
    /// An exception nothing else caught on the UI thread: logged, said in a message, and the app carries on. A failure
    /// ReactiveUI was left holding arrives wrapped in its UnhandledErrorException, and it's the cause inside that's shown.
    /// </summary>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var exception = e.Exception is UnhandledErrorException { InnerException: { } inner } ? inner : e.Exception;
        Log.Error(exception, "Unhandled exception on the UI thread");
        if (!_errorGuard.Admit(DateTime.Now))
        {
            Log.Fatal("Unhandled exceptions kept coming, more than {Count} in {Window}: closing", UnhandledErrorGuard.MaxFailures, UnhandledErrorGuard.Window);
            return;
        }

        e.Handled = true;
        ShowError(
            Failure.Of(exception).Text
            + Environment.NewLine + Environment.NewLine
            + "The app is still running. If something looks wrong, close the app and open it again.",
            MessageBoxImage.Error);
    }

    /// <summary>A message over the main window. One at a time: another arriving while one is up is only logged.</summary>
    private void ShowError(string message, MessageBoxImage image)
    {
        if (_isShowingError)
        {
            return;
        }

        _isShowingError = true;
        try
        {
            if (MainWindow is { IsVisible: true } owner)
            {
                MessageBox.Show(owner, message, "TinapayanPreweigh", MessageBoxButton.OK, image);
            }
            else
            {
                MessageBox.Show(message, "TinapayanPreweigh", MessageBoxButton.OK, image);
            }
        }
        finally
        {
            _isShowingError = false;
        }
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        Log.Fatal(e.ExceptionObject as Exception, "Unhandled exception ({IsTerminating})", e.IsTerminating);
    }

    /// <summary>A task that failed with nothing awaiting it: nothing else would ever hear of it.</summary>
    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Log.Warning(e.Exception, "A task failed with nothing awaiting it");
        e.SetObserved();
    }
}
