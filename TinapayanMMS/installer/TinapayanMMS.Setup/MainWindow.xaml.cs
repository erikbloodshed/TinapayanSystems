using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup;

/// <summary>
/// Setup's window: its pages bind to <see cref="SetupState"/>, and its buttons call it. With /passive it shows the
/// progress alone, its buttons hidden. Closing it is Cancel, or Close on the last page.
/// </summary>
internal sealed partial class MainWindow : Window
{
    private readonly SetupState state;
    private bool closingForGood;
    private bool passwordShown;

    public MainWindow(SetupState state, bool passive)
    {
        this.state = state;
        InitializeComponent();
        DataContext = state;
        Shield.Source = Imaging.CreateBitmapSourceFromHIcon(SystemIcons.Shield.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        if (passive)
        {
            Buttons.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>The roles the This PC page offers.</summary>
    public static IReadOnlyList<PcRole> Roles { get; } = [PcRole.Workstation, PcRole.Server];

    /// <summary>Setup is ending: the window closes, rather than taking its closing for Cancel.</summary>
    public void CloseForGood()
    {
        closingForGood = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (closingForGood)
        {
            return;
        }

        e.Cancel = true;
        if (state.Page is SetupPage.Done or SetupPage.Failed or SetupPage.Newer)
        {
            state.Close();
        }
        else
        {
            state.Cancel();
        }
    }

    private async void OnNext(object sender, RoutedEventArgs e) => await state.NextAsync().ConfigureAwait(true);

    private void OnBack(object sender, RoutedEventArgs e) => state.Back();

    private void OnCancel(object sender, RoutedEventArgs e) => state.Cancel();

    private async void OnSearchAgain(object sender, RoutedEventArgs e) => await state.SearchAsync().ConfigureAwait(true);

    private async void OnCheckServer(object sender, RoutedEventArgs e) => await state.CheckAddressAsync().ConfigureAwait(true);

    private void OnPostgresPasswordChanged(object sender, RoutedEventArgs e) => state.SetPostgresPassword(((PasswordBox)sender).Password);

    private void OnCopyServer(object sender, RoutedEventArgs e) =>
        Clipboard.SetText($"MMS Server: {state.AddressForOthers}{Environment.NewLine}Certificate fingerprint: {state.FingerprintForOthers}");

    private void OnShowPassword(object sender, RoutedEventArgs e)
    {
        passwordShown = !passwordShown;
        PostgresShown.Text = passwordShown ? state.GeneratedPostgresPassword : "••••••••••••••••";
        ShowPassword.Content = passwordShown ? "Hide" : "Show";
    }

    private void OnCopyPassword(object sender, RoutedEventArgs e)
    {
        if (state.GeneratedPostgresPassword is { } password)
        {
            Clipboard.SetText(password);
        }
    }

    private void OnOpenLog(object sender, RoutedEventArgs e)
    {
        if (state.LogFile is { } log)
        {
            Process.Start(new ProcessStartInfo(log) { UseShellExecute = true })?.Dispose();
        }
    }
}
