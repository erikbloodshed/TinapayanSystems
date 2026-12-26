using System.ComponentModel;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.Presentation.Suppliers;

namespace TinapayanMMS.Components.Layout;

/// <summary>A record open in a view, as the window's tabs show it.</summary>
/// <param name="Key">What tells it from the others for as long as it's open.</param>
/// <param name="Title">The name on its tab.</param>
/// <param name="Address">Its address.</param>
/// <param name="IsActive">Whether it's the one its view shows.</param>
/// <param name="IsPreview">Whether the next record picked in the list takes its place.</param>
/// <param name="IsBlank">Whether it's the new one, untouched, that its view shows while nothing is open in it.</param>
/// <param name="Form">Its form, which may hold unsaved changes.</param>
/// <param name="Activate">Makes it the one its view shows.</param>
/// <param name="Keep">Keeps it open: it's no longer the preview.</param>
/// <param name="CloseAsync">Closes it, asking about its unsaved changes; false when it stays.</param>
public sealed record WorkspaceRecord(
    object Key, string Title, string Address, bool IsActive, bool IsPreview, bool IsBlank, IUnsavedChangesScreen Form,
    Action Activate, Action Keep, Func<Task<bool>> CloseAsync);

/// <summary>
/// What the window's tabs (<see cref="WorkspaceState"/>) ask of a screen whose forms can hold unsaved changes. The screen's
/// state owns the forms: their edits, undo and saving are its own.
/// </summary>
public interface IWorkspaceView
{
    /// <summary>The screen's address, as the Menu has it (<see cref="AppMenu"/>).</summary>
    string Address { get; }

    /// <summary>The records open in it, each with a tab.</summary>
    IReadOnlyList<WorkspaceRecord> Records { get; }

    /// <summary>The form of a screen that opens no records in tabs; null for one that does.</summary>
    IUnsavedChangesScreen? Form { get; }

    /// <summary>How many tabs it would have with a new record started in it.</summary>
    int TabsWithNew { get; }

    /// <summary>What it asks before it has more tabs (<see cref="RecordViewState{TForm, TCheck}.HasRoomFor"/>); one that opens no records asks nothing.</summary>
    Func<int, bool>? HasRoomFor { set; }

    /// <summary>Raised when anything its tabs show has changed, on whichever thread changed it.</summary>
    event Action? Changed;
}

/// <summary>A record view's (Items, the numbered forms): a tab a record.</summary>
public sealed class RecordWorkspaceView<TForm>(string address, RecordViewState<TForm> view) : IWorkspaceView
    where TForm : ScreenState, ITabForm, IDisposable
{
    public string Address => address;

    public IReadOnlyList<WorkspaceRecord> Records => [.. view.Tabs.All.Select(tab => new WorkspaceRecord(
        tab, tab.Form.TabTitle, RecordAddress.Of(address, tab), tab == view.Tabs.Active, tab.IsPreview, view.IsBlank(tab), tab.Form,
        () => view.Show(tab), () => view.Keep(tab), () => view.CloseTabAsync(tab)))];

    public IUnsavedChangesScreen? Form => null;

    public int TabsWithNew => view.TabsWithNew;

    public Func<int, bool>? HasRoomFor { set => view.HasRoomFor = value; }

    public event Action? Changed
    {
        add => view.Tabs.Changed += value;
        remove => view.Tabs.Changed -= value;
    }
}

/// <summary>Suppliers': one form beside its list, and one tab.</summary>
public sealed class SuppliersWorkspaceView : IWorkspaceView, IDisposable
{
    private readonly SuppliersState _state;

    public SuppliersWorkspaceView(SuppliersState state)
    {
        _state = state;
        state.PropertyChanged += OnStateChanged;
    }

    public string Address => "suppliers";

    public IReadOnlyList<WorkspaceRecord> Records => [];

    public IUnsavedChangesScreen Form => _state;

    public int TabsWithNew => 1;

    public Func<int, bool>? HasRoomFor
    {
        set { }
    }

    public event Action? Changed;

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e) => Changed?.Invoke();

    public void Dispose() => _state.PropertyChanged -= OnStateChanged;
}
