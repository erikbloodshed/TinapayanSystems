using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Presentation.Screens;

namespace TinapayanMMS.Components.Layout;

/// <summary>A screen open in the window: once each, but Home, which is open as often as there are Home tabs, each at an address of its own.</summary>
/// <param name="Entry">The screen, as the Menu lists it.</param>
/// <param name="Address">Its address, or this Home's: "home", "home/2".</param>
public sealed record OpenScreen(MenuEntry Entry, string Address)
{
    public bool IsHome => Entry == MenuEntry.Home;
}

/// <summary>A tab of the window: a screen, or a record open in one.</summary>
/// <param name="Module">The module it belongs to, whose icon it has.</param>
/// <param name="Screen">The screen.</param>
/// <param name="Record">The record; null for the screen itself, of one that opens none.</param>
/// <param name="Form">The form that may hold unsaved changes, if it has one.</param>
/// <param name="IsShowing">Whether it's the one the window shows.</param>
public sealed record WorkspaceTab(MenuModule Module, OpenScreen Screen, WorkspaceRecord? Record, IUnsavedChangesScreen? Form, bool IsShowing)
{
    public object Key => Record?.Key ?? Screen.Address;

    public string Title => Record?.Title ?? Screen.Entry.Label;

    public string Address => Record?.Address ?? Screen.Address;

    public bool IsDirty => Form is { HasUnsavedChanges: true };

    public bool IsPreview => Record is { IsPreview: true } && !IsDirty;
}

/// <summary>
/// The window's tabs (docs/adr/0056): the screens opened, in the order they were, each as the records open in it, a new one while
/// it has none, or as itself when it has no records. It only orders them: the address says which one shows, and each screen's state owns its forms. One per
/// page the window loads.
/// </summary>
public sealed class WorkspaceState : IDisposable
{
    /// <summary>The most tabs open at once (docs/adr/0057): with more, an order's number no longer shows whole across the shop's screens.</summary>
    public const int MostTabs = 9;

    private static readonly string NoRoom = FormattableString.Invariant($"Limit of {MostTabs} tabs reached. Close one first.");

    private readonly NavigationManager _navigation;
    private readonly Confirmations _confirmations;
    private readonly Notices _notices;
    private readonly IDisposable _moves;
    private readonly IReadOnlyList<IWorkspaceView> _views;
    private readonly List<OpenScreen> _open = [];

    // The screen the address said last, and the Home being left for what's picked on it.
    private OpenScreen? _at;
    private OpenScreen? _leaving;

    // Whether the error showing is NoRoom, which goes once there's room.
    private bool _saysNoRoom;

    // What opens a screen can come on any thread (a load's end); the tabs are read on the page's.
    private readonly Lock _gate = new();

    public WorkspaceState(NavigationManager navigation, IEnumerable<IWorkspaceView> views, Confirmations confirmations, Notices notices)
    {
        _navigation = navigation;
        _confirmations = confirmations;
        _notices = notices;
        _views = [.. views];
        notices.Changed += OnNotice;
        navigation.LocationChanged += OnMoved;
        _moves = navigation.RegisterLocationChangingHandler(OnMoving);
        foreach (var view in _views)
        {
            view.Changed += OnViewsChanged;
            view.HasRoomFor = records => At(view.Address) is not { } screen || HasRoomFor(screen, records);
        }

        _at = Showing;
        if (_at is { } screen)
        {
            Open(screen);
        }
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
    public static bool CanClose(WorkspaceTab tab, IReadOnlyList<WorkspaceTab> tabs) => !IsScreen(tab) || tabs.Count > 1;

    /// <summary>Whether <paramref name="tab"/> stands for its screen: one with no records, or whose only one is new and untouched.</summary>
    private static bool IsScreen(WorkspaceTab tab) => tab.Record is null or { IsBlank: true };

    /// <summary>Shows <paramref name="tab"/>, by its address.</summary>
    public void Show(WorkspaceTab tab)
    {
        _leaving = null;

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
    /// Whether there's room for the screen at <paramref name="address"/>: it's open already, or there are fewer than
    /// <see cref="MostTabs"/>; and for a new record in it, with <paramref name="forNew"/>. Says so when there isn't.
    /// </summary>
    public bool HasRoomAt(string address, bool forNew = false)
    {
        // A bare address its page moves on from (stock-control, reports) opens one of those under it.
        var screen = At(address) ?? (address.Length > 0 && AppMenu.ScreenUnder(address) is { Address: { } under } ? At(under) : null);
        return screen is null || HasRoomFor(screen, forNew ? ViewOf(screen)?.TabsWithNew ?? 1 : 1);
    }

    // Whether the screen may have that many tabs. Home is gone to where one is open already, and the Home something was picked on
    // gives its tab up.
    private bool HasRoomFor(OpenScreen screen, int count)
    {
        var tabs = Tabs;
        var own = tabs.Count(tab => screen.IsHome ? tab.Screen.IsHome : tab.Screen == screen);
        var others = tabs.Count(tab => tab.Screen != screen && !(tab.Screen == _leaving && _leaving == _at));
        if (count <= own || others + count <= MostTabs)
        {
            return true;
        }

        SayNoRoom();
        return false;
    }

    private void SayNoRoom()
    {
        _notices.ShowError(NoRoom);
        _saysNoRoom = true;
    }

    private void OnNotice(NoticeKind kind, string? message)
    {
        if (kind == NoticeKind.Error)
        {
            _saysNoRoom = false;
        }
    }

    // While no screen shows, the window is on its way to one: the first, or from a bare address.
    private ValueTask OnMoving(LocationChangingContext context)
    {
        if (Showing is not null && !HasRoomAt(_navigation.ScreenPath(context.TargetLocation)))
        {
            _leaving = null;
            context.PreventNavigation();
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Opens another Home, in a tab after the rest: the strip's +.</summary>
    public void OpenHome()
    {
        if (Tabs.Count >= MostTabs)
        {
            SayNoRoom();
            return;
        }

        OpenScreen home;
        lock (_gate)
        {
            var addresses = Enumerable.Range(1, _open.Count + 1).Select(n => n == 1 ? HomeAddress : FormattableString.Invariant($"{HomeAddress}/{n}"));
            home = new(MenuEntry.Home, addresses.First(address => _open.All(screen => screen.Address != address)));
            _open.Add(home);
        }

        _navigation.NavigateTo(home.Address);
        Changed?.Invoke();
    }

    /// <summary>What's opened next takes the place of the Home showing: something was picked on it.</summary>
    public void LeaveHome() => _leaving = Showing is { IsHome: true } home ? home : null;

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

        // Its form goes too, for a fresh one the next time: what's picked in it but isn't a change to save would still be there.
        // Once the window has moved on, so its page doesn't put the fresh one's address in the history.
        if (tab.Record is { IsBlank: true } blank)
        {
            Leave(tab.Screen);
            await ArriveAsync(_ => true);
            await blank.CloseAsync();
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

        // The screen showing stays once its last record has closed, on a new one, its list there to pick another from.
        if (IsScreen(tab) || (tab.Screen != Showing && ViewOf(tab.Screen)?.Records.All(record => record.IsBlank) != false))
        {
            Leave(tab.Screen);
        }
    }

    // There's room again: what said there wasn't goes.
    private void ClearNoRoom()
    {
        if (_saysNoRoom && Tabs.Count < MostTabs)
        {
            _notices.ShowError(null);
        }
    }

    // The tab before it shows in its place, or else the one after, as a view's tabs do.
    private void Leave(OpenScreen screen)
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

        ClearNoRoom();
        Changed?.Invoke();
    }

    private static string HomeAddress => MenuEntry.Home.Address!;

    private OpenScreen? Showing => At(_navigation.ScreenPath());

    private static OpenScreen? At(string path) =>
        AppMenu.ScreenAt(path) is { } entry ? new(entry, entry == MenuEntry.Home ? path.ToLowerInvariant() : entry.Address!) : null;

    private IWorkspaceView? ViewOf(OpenScreen screen) => _views.FirstOrDefault(view => view.Address == screen.Address);

    private IEnumerable<WorkspaceTab> TabsOf(OpenScreen screen, bool isShowing)
    {
        var module = AppMenu.ModuleOf(screen.Entry);
        var view = ViewOf(screen);
        return view is { Records: { Count: > 0 } records }
            ? records.Select(record => new WorkspaceTab(module, screen, record, record.Form, isShowing && record.IsActive))
            : [new WorkspaceTab(module, screen, null, view?.Form, isShowing)];
    }

    private void OnMoved(object? sender, LocationChangedEventArgs e)
    {
        // Home, as the Menu, Find and Back have it, is one open already, whichever: only the + opens another.
        if (Showing is { IsHome: true } home && OpenHomeBut(home) is { } other)
        {
            _navigation.NavigateTo(other.Address, replace: true);
            return;
        }

        // Said by what's picked, not read from the event: the web view tells of Back as it does of a link.
        var left = _leaving is { } picked && picked == _at ? picked : null;
        (_at, _leaving) = (Showing, null);
        if (_at is { } screen)
        {
            if (left is not null && !screen.IsHome)
            {
                TakePlace(left, screen);
            }

            Open(screen);
        }

        Changed?.Invoke();
    }

    // The Home to show for one that isn't open: the one showing, or else the first; null when it's open itself, or none is.
    private OpenScreen? OpenHomeBut(OpenScreen home)
    {
        lock (_gate)
        {
            return _open.Contains(home) ? null : _at is { IsHome: true } at && _open.Contains(at) ? at : _open.Find(screen => screen.IsHome);
        }
    }

    // The Home's tab is the screen's now; one open already has its own, and the Home's just goes.
    private void TakePlace(OpenScreen home, OpenScreen screen)
    {
        lock (_gate)
        {
            var at = _open.IndexOf(home);
            if (at >= 0 && _open.Contains(screen))
            {
                _open.RemoveAt(at);
            }
            else if (at >= 0)
            {
                _open[at] = screen;
            }
        }
    }

    private void Open(OpenScreen screen)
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
    // doesn't, nor a blank one kept: every record screen has a blank one from the start.
    private void OnViewsChanged()
    {
        foreach (var view in _views.Where(view => view.Records.Any(record => record is { IsPreview: false, IsBlank: false })))
        {
            if (At(view.Address) is { } screen)
            {
                Open(screen);
            }
        }

        ClearNoRoom();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _moves.Dispose();
        _notices.Changed -= OnNotice;
        _navigation.LocationChanged -= OnMoved;
        foreach (var view in _views)
        {
            view.Changed -= OnViewsChanged;
            view.HasRoomFor = null;
        }
    }
}
