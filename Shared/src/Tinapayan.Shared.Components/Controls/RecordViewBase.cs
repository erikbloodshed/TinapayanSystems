using System.Reactive.Disposables;
using Microsoft.AspNetCore.Components;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// A record view's page (Sub-Recipes): its address names the tab showing, so the browser's Back and Forward step
/// between the tabs and records shown. A saved record's tab is at sub-recipes/42; a new one's at sub-recipes/new/3,
/// the tab's own number (RecordTab.Number), which still finds the tab once it's saved; and the view with no tab open at
/// sub-recipes. An address names what to show (a record opens as a pick in the list would, in its tab or the preview
/// tab), and what the view shows goes into the address: a tab shown or opened adds the address to the history, while a new
/// record saved, or the view's bare address, has its place taken.
/// </summary>
public abstract class RecordViewBase<TView, TForm> : ScreenBase<TView>
    where TView : ScreenState, IRecordView<TForm>
    where TForm : ScreenState, ITabForm, IDisposable
{
    /// <summary>The address last acted on, so the same one given again opens nothing.</summary>
    private (int? Id, int? Number) _addressOpened;

    /// <summary>The tab, and the record it held, the address last followed.</summary>
    private (RecordTab<TForm>? Tab, int RecordId) _followed;

    /// <summary>A saved record in the address, opened in its tab or the preview tab.</summary>
    [Parameter] public int? Id { get; set; }

    /// <summary>A tab's own number in the address, a new record's (sub-recipes/new/3).</summary>
    [Parameter] public int? Number { get; set; }

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [Inject] private IServiceProvider PageServices { get; set; } = null!;

    /// <summary>The view's address, "sub-recipes".</summary>
    protected abstract string AddressRoot { get; }

    /// <summary>The address of <paramref name="tab"/>, or the view's own with none.</summary>
    protected string AddressOf(RecordTab<TForm>? tab) => tab switch
    {
        null => AddressRoot,
        { Form.RecordId: > 0 and var id } => $"{AddressRoot}/{id}",
        _ => $"{AddressRoot}/new/{tab.Number}",
    };

    /// <summary>A tab's ✕ on the strip (RecordTabStrip): asks about its changes first, showing it, and stays on Cancel.</summary>
    protected Task CloseTabAsync(RecordTab<TForm> tab) => State!.CloseTabAsync(tab);

    // The record in the address is the load's to open, at its end, its list fresh only then. A tab's number is shown now.
    protected override void OnInitialized()
    {
        base.OnInitialized();
        var view = State!;
        view.Tabs.Changed += OnTabsChanged;
        AddSubscription(Disposable.Create(() => view.Tabs.Changed -= OnTabsChanged));

        // What Settings changed (a unit, a role, a default) reaches the view and every tab as Settings closes over it.
        if (PageServices.GetService<ISettingsDialog>() is { } settings)
        {
            AddSubscription(settings.OnClosed(() => view.LoadCommand.ExecuteAsync()));
        }

        _addressOpened = (Id, Number);
        if (Id is { } id)
        {
            view.OpenRecordOnLoad(id);
        }
        else
        {
            view.StopOpeningRecord();
            if (Number is { } number)
            {
                view.ShowNumbered(number);
            }

            FollowTab(replace: true);
        }
    }

    // An address that changed: Back, Forward, a link from another screen, a tab clicked. Not the one the view opened on,
    // which this is called for too, once the load is back.
    protected override async Task OnParametersSetAsync()
    {
        if ((Id, Number) == _addressOpened)
        {
            return;
        }

        _addressOpened = (Id, Number);
        if (Id is { } id)
        {
            State!.OpenRecord(id);

            // Not in the list: added since by another PC, or gone. The list is read again, as when the view opens.
            if (State.IsOpeningRecord)
            {
                await State.LoadCommand.ExecuteAsync();
            }
        }
        else
        {
            State!.StopOpeningRecord();
            if (Number is { } number)
            {
                State.ShowNumbered(number);
            }
        }

        // The tab the address found, under its own address: a new record's, saved since, is at its record's now.
        FollowTab(replace: true);
    }

    /// <summary>The page has gone: the window shows another view, or another visit's page shows this one.</summary>
    private bool _isGone;

    // A load has opened the record in the address, or found it gone (deleted): then the address is the tab showing's.
    protected override void OnStateChanged(string? propertyName)
    {
        base.OnStateChanged(propertyName);
        if (propertyName == nameof(IRecordView<>.IsOpeningRecord))
        {
            _ = InvokeAsync(() => FollowTab(replace: true));
        }
    }

    // The tab showing changed, or its record did: on whichever thread changed it.
    private void OnTabsChanged() => _ = InvokeAsync(() => FollowTab(replace: false));

    /// <summary>
    /// Moves the address to the tab showing. A tab shown, opened or showing another record adds to the history, so Back
    /// returns to the one before; a new record that's been saved, or the view's bare address, has its place taken
    /// (<paramref name="replace"/> too), so Back doesn't come back to an address that names the same tab. Only while the
    /// address is still this view's: a change that comes in after a link, Back or the activity bar has left it (a load
    /// still running, a change queued before the page went) would otherwise take the window back to the view.
    /// </summary>
    private void FollowTab(bool replace)
    {
        var view = State!;
        if (_isGone || view.IsOpeningRecord)
        {
            return;
        }

        var current = Navigation.ToBaseRelativePath(Navigation.Uri).Split('?', '#')[0].Trim('/');
        if (!IsOwnAddress(current))
        {
            return;
        }

        var tab = view.Tabs.Active;
        var recordId = tab?.Form.RecordId ?? 0;
        var address = AddressOf(tab);
        var saved = tab is not null && tab == _followed.Tab && _followed.RecordId == 0 && recordId > 0;
        _followed = (tab, recordId);
        if (!string.Equals(current, address, StringComparison.OrdinalIgnoreCase))
        {
            MoveAddressTo(address, replace || saved || string.Equals(current, AddressRoot, StringComparison.OrdinalIgnoreCase));
        }

        _addressOpened = tab is null ? (null, null) : recordId > 0 ? (recordId, null) : (null, tab.Number);
    }

    /// <summary>Whether <paramref name="path"/> is this view's: "sub-recipes", or under it.</summary>
    private bool IsOwnAddress(string path) =>
        string.Equals(path, AddressRoot, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(AddressRoot + "/", StringComparison.OrdinalIgnoreCase);

    protected override void Dispose(bool disposing)
    {
        _isGone = true;
        base.Dispose(disposing);
    }
}
