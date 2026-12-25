using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Presentation.Screens;

namespace TinapayanMMS.Components.Layout;

/// <summary>A tab of the window: a screen, or a record open in one.</summary>
/// <param name="Module">The module it belongs to, whose icon it has.</param>
/// <param name="Screen">The screen, as the Menu lists it.</param>
/// <param name="Record">The record; null for the screen itself, while none is open in it.</param>
/// <param name="Form">The form that may hold unsaved changes, if it has one.</param>
/// <param name="IsShowing">Whether it's the one the window shows.</param>
public sealed record WorkspaceTab(MenuModule Module, MenuEntry Screen, WorkspaceRecord? Record, IUnsavedChangesScreen? Form, bool IsShowing)
{
    public object Key => Record?.Key ?? Screen;

    public string Title => Record?.Title ?? Screen.Label;

    public string Address => Record?.Address ?? Screen.Address!;

    public bool IsDirty => Form is { HasUnsavedChanges: true };

    public bool IsPreview => Record is { IsPreview: true } && !IsDirty;
}

/// <summary>
/// The window's tabs (docs/adr/0056): the screens opened, in the order they were, each as the records open in it, or as itself
/// while it has none. It only orders them: the address says which one shows, and each screen's state owns its forms. One per
/// page the window loads.
/// </summary>
public sealed class WorkspaceState : IDisposable
{
    private readonly NavigationManager _navigation;
    private readonly Confirmations _confirmations;
    private readonly IReadOnlyList<IWorkspaceView> _views;
    private readonly List<MenuEntry> _open = [];

    // What opens a screen can come on any thread (a load's end); the tabs are read on the page's.
    private readonly Lock _gate = new();

    public WorkspaceState(NavigationManager navigation, IEnumerable<IWorkspaceView> views, Confirmations confirmations)
    {
        _navigation = navigation;
        _confirmations = confirmations;
        _views = [.. views];
        navigation.LocationChanged += OnMoved;
        foreach (var view in _views)
        {
            view.Changed += OnViewsChanged;
        }

        OpenShowing();
    }

    /// <summary>Raised when the tabs change, or whether there's a screen to go back or forward to; on any thread.</summary>
    public event Action? Changed;

    /// <summary>Whether the web view's history has an address before the one showing, and after it.</summary>
    public bool CanGoBack { get; private set; }

    /// <inheritdoc cref="CanGoBack"/>
    public bool CanGoForward { get; private set; }

    public void SetHistory(bool canGoBack, bool canGoForward)
    {
        (CanGoBack, CanGoForward) = (canGoBack, canGoForward);
        Changed?.Invoke();
    }

    /// <summary>The tabs, in their order along the strip.</summary>
    public IReadOnlyList<WorkspaceTab> Tabs
    {
        get
        {
            var showing = Showing;
            lock (_gate)
            {
                return [.. _open.SelectMany(screen => TabsOf(screen, screen == showing))];
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="tab"/> may be closed: any but a screen with nothing open in it that's the only one, as there'd be
    /// nothing to show.
    /// </summary>
    public static bool CanClose(WorkspaceTab tab, IReadOnlyList<WorkspaceTab> tabs) => tab.Record is not null || tabs.Count > 1;

    /// <summary>Shows <paramref name="tab"/>, by its address.</summary>
    public void Show(WorkspaceTab tab)
    {
        // A view that isn't showing has no page to follow its address yet: made the one it shows now, its page opens on it, not on
        // the one it showed last until its load is done.
        if (tab.Screen != Showing)
        {
            tab.Record?.Activate();
        }

        if (!string.Equals(_navigation.ScreenPath(), tab.Address, StringComparison.OrdinalIgnoreCase))
        {
            _navigation.NavigateTo(tab.Address);
        }
    }

    /// <summary>
    /// Shows the tab <paramref name="by"/> along from the one showing, round from the last to the first, and waits for it to. False when
    /// it's the same tab still.
    /// </summary>
    public async Task<bool> StepAsync(int by)
    {
        var tabs = Tabs;
        if (tabs.Count == 0)
        {
            return false;
        }

        var at = tabs.ToList().FindIndex(tab => tab.IsShowing);
        var next = tabs[at < 0 ? (by > 0 ? 0 : tabs.Count - 1) : (at + by + tabs.Count) % tabs.Count];
        if (next.IsShowing)
        {
            return false;
        }

        Show(next);
        return await ArriveAsync(tab => tab.Key.Equals(next.Key));
    }

    /// <summary>Closes the tab showing, as its ✕ does, and waits for another to show. False when it stays.</summary>
    public async Task<bool> CloseShowingAsync()
    {
        if (Tabs.FirstOrDefault(tab => tab.IsShowing) is not { } showing)
        {
            return false;
        }

        await CloseAsync(showing);
        if (Tabs.Any(tab => tab.Key.Equals(showing.Key)))
        {
            return false;
        }

        await ArriveAsync(_ => true);
        return true;
    }

    // The web view tells of a new address a moment after it's asked for one, and a record's page follows it after that: until then
    // the tab left is the one that shows. A move that's refused never comes, so it's waited for only so long.
    private async Task<bool> ArriveAsync(Func<WorkspaceTab, bool> isThere)
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Look()
        {
            if (Tabs.Any(tab => tab.IsShowing && isThere(tab)))
            {
                arrived.TrySetResult();
            }
        }

        Changed += Look;
        try
        {
            Look();
            await arrived.Task.WaitAsync(TimeSpan.FromSeconds(1));
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            Changed -= Look;
        }
    }

    /// <summary>
    /// Closes <paramref name="tab"/>. One with unsaved changes is shown first, then asked about, and stays on Cancel or when its
    /// Save is refused.
    /// </summary>
    public async Task CloseAsync(WorkspaceTab tab)
    {
        if (!CanClose(tab, Tabs))
        {
            return;
        }

        // In the screen showing, its page follows the tab the view shows as it asks: a move from here as well would put the address in the
        // history twice.
        if (tab.IsDirty && tab.Screen != Showing)
        {
            Show(tab);
        }

        // Its page may not be up yet to answer what its form asks.
        using (tab.Form is ScreenState screen ? _confirmations.AnswerFor(screen) : null)
        {
            var isClosed = tab.Record is { } record
                ? await record.CloseAsync()
                : tab.Form is not { } form || await form.ResolveUnsavedChangesAsync(revert: true);
            if (!isClosed)
            {
                return;
            }
        }

        // The screen showing stays once its last record has closed, its list there to pick another from.
        if (tab.Record is null || (tab.Screen != Showing && ViewOf(tab.Screen) is not { Records.Count: > 0 }))
        {
            Leave(tab.Screen);
        }
    }

    // The tab before it shows in its place, or else the one after, as a view's tabs do.
    private void Leave(MenuEntry screen)
    {
        var at = Tabs.ToList().FindIndex(tab => tab.Screen == screen);
        lock (_gate)
        {
            _open.Remove(screen);
        }

        if (screen == Showing && Tabs is { Count: > 0 } left)
        {
            Show(left[Math.Max(at - 1, 0)]);
        }

        Changed?.Invoke();
    }

    private MenuEntry? Showing => AppMenu.ScreenAt(_navigation.ScreenPath());

    private IWorkspaceView? ViewOf(MenuEntry screen) => _views.FirstOrDefault(view => view.Address == screen.Address);

    private IEnumerable<WorkspaceTab> TabsOf(MenuEntry screen, bool isShowing)
    {
        var module = AppMenu.ModuleOf(screen);
        var view = ViewOf(screen);
        return view is { Records: { Count: > 0 } records }
            ? records.Select(record => new WorkspaceTab(module, screen, record, record.Form, isShowing && record.IsActive))
            : [new WorkspaceTab(module, screen, null, view?.Form, isShowing)];
    }

    private void OnMoved(object? sender, LocationChangedEventArgs e)
    {
        OpenShowing();
        Changed?.Invoke();
    }

    private void OpenShowing()
    {
        if (Showing is { } screen)
        {
            Open(screen);
        }
    }

    private void Open(MenuEntry screen)
    {
        lock (_gate)
        {
            if (!_open.Contains(screen))
            {
                _open.Add(screen);
            }
        }
    }

    // A record kept open in a screen that hasn't been opened (the orders Reorder Stock makes) opens its screen's tabs. The preview
    // doesn't: Items has a blank one from the start.
    private void OnViewsChanged()
    {
        foreach (var view in _views.Where(view => view.Records.Any(record => !record.IsPreview)))
        {
            if (AppMenu.ScreenAt(view.Address) is { } screen)
            {
                Open(screen);
            }
        }

        Changed?.Invoke();
    }

    public void Dispose()
    {
        _navigation.LocationChanged -= OnMoved;
        foreach (var view in _views)
        {
            view.Changed -= OnViewsChanged;
        }
    }
}
