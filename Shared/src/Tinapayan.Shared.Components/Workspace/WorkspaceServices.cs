using Microsoft.Extensions.DependencyInjection.Extensions;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Workspace;

/// <summary>Registers the Menu and the window's tabs (docs/adr/0020-one-way-around-the-apps.md).</summary>
public static class WorkspaceServices
{
    /// <summary>The page's Menu and tabs, over the app's <paramref name="modules"/>.</summary>
    public static IServiceCollection AddWorkspace(this IServiceCollection services, IReadOnlyList<MenuModule> modules)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new AppMenu(modules));
        services.AddScoped<MainMenuState>();
        services.AddScoped<WorkspaceState>();
        return services;
    }

    /// <summary>
    /// A record view at <paramref name="address"/>: its records have tabs in the window (<see cref="WorkspaceState"/>), which asks about
    /// each one's unsaved changes as it closes (<see cref="UnsavedChangesGuard"/>).
    /// </summary>
    public static IServiceCollection AddRecordView<TView, TForm, TCheck>(this IServiceCollection services, string address)
        where TView : RecordViewState<TForm, TCheck>
        where TForm : ScreenState, ITabForm, IDisposable
        where TCheck : class
    {
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<TView>());
        services.AddScoped<IWorkspaceView>(provider => new RecordWorkspaceView<TForm, TCheck>(address, provider.GetRequiredService<TView>()));
        return services;
    }
}
