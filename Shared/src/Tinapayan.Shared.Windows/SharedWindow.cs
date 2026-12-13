using Microsoft.Maui.LifecycleEvents;
using Tinapayan.Shared.Components.App;

namespace Tinapayan.Shared.Windows;

/// <summary>Gives the app the window its pages' title bar works.</summary>
public static class SharedWindow
{
    /// <summary>The window's file dialogs and its title bar for the pages (IFileDialogs, IAppWindow), and the window set up as it's made.</summary>
    public static MauiAppBuilder UseSharedWindow(this MauiAppBuilder builder)
    {
        builder.Services.AddSingleton<IFileDialogs, FileDialogs>();
        builder.Services.AddSingleton<AppWindowChrome>();
        builder.Services.AddSingleton<IAppWindow>(provider => provider.GetRequiredService<AppWindowChrome>());
        return builder.ConfigureLifecycleEvents(events => events.AddWindows(windows => windows
            .OnWindowCreated(WindowsWindow.Configure)
            .OnPlatformMessage(WindowsWindow.OnMessage)));
    }
}
