using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Windows;
using TinapayanRMS.Components;
using TinapayanRMS.Presentation.App;

namespace TinapayanRMS.Maui;

/// <summary>The app's one window, over the page that holds the web view.</summary>
public sealed class App(IServiceProvider services) : Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        // The window's title, which the taskbar and Alt+Tab show; the page's title bar shows its heading instead.
        // With the company's name as this PC last had it: the title bar gives the window the one saved (IAppWindow.SetTitle).
        var title = new MainWindowState(services.GetRequiredService<IViewStateStore>()).Title;
        var window = new Window(new MainPage(typeof(Routes))) { Title = title };

        // The window closing ends the app, as Windows ending the session does (WindowsWindow).
        window.Destroying += (_, _) => AppStartAndEnd.End(services);
        return window;
    }
}
