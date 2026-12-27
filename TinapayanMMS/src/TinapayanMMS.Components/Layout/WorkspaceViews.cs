using System.ComponentModel;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.Presentation.Suppliers;

namespace TinapayanMMS.Components.Layout;

/// <summary>A record open in a view, as the window's tab that has it shows it.</summary>
/// <param name="Key">What tells it from the others for as long as it's open.</param>
/// <param name="Name">Its number or name, which its tab's tooltip has.</param>
/// <param name="Address">Its address.</param>
/// <param name="IsKept">Whether its view opened it to be kept, for a tab of its own.</param>
/// <param name="Form">Its form, which may hold unsaved changes.</param>
/// <param name="IsBlank">Whether it's a new record with nothing typed.</param>
/// <param name="Activate">Makes it the one its view shows; given a saved record's id, the one its view opens that in.</param>
/// <param name="Release">Lets go of it, asking nothing.</param>
public sealed record WorkspaceRecord(object Key, string Name, string Address, bool IsKept, IUnsavedChangesScreen Form, bool IsBlank, Action<int?> Activate, Action Release);

/// <summary>
/// What the window's tabs (<see cref="WorkspaceState"/>) ask of a screen whose forms can hold unsaved changes. The screen's
/// state owns the forms: their edits, undo and saving are its own.
/// </summary>
public interface IWorkspaceView
{
    /// <summary>The screen's address, as the Menu has it (<see cref="AppMenu"/>).</summary>
    string Address { get; }

    /// <summary>The records open in it.</summary>
    IReadOnlyList<WorkspaceRecord> Records { get; }

    /// <summary>The form of a screen that opens no records in tabs; null for one that does.</summary>
    IUnsavedChangesScreen? Form { get; }

    /// <summary>Whether its record <paramref name="id"/> was deleted here: its address is none to go back to.</summary>
    bool IsDeleted(int id);

    /// <summary>
    /// Shows a new record for a tab that comes to it, one no other tab has (<paramref name="isTaken"/>, by its key), and returns its key;
    /// null for a screen that opens none.
    /// </summary>
    object? ShowBlank(Func<object, bool> isTaken);

    /// <summary>What it asks before it keeps a record in a tab of its own; one that opens no records asks nothing.</summary>
    Func<bool>? MayAddTab { set; }

    /// <summary>Raised when anything its tabs show has changed, on whichever thread changed it.</summary>
    event Action? Changed;
}

/// <summary>A record view's (Items, the numbered forms): each tab at it has a record of its own, new or saved.</summary>
public sealed class RecordWorkspaceView<TForm> : IWorkspaceView
    where TForm : ScreenState, ITabForm, IDisposable
{
    private readonly RecordViewState<TForm> _view;

    public RecordWorkspaceView(string address, RecordViewState<TForm> view)
    {
        (Address, _view) = (address, view);
        view.OpensInPlace = true;
    }

    public string Address { get; }

    public IReadOnlyList<WorkspaceRecord> Records => [.. _view.Tabs.All.Select(tab => new WorkspaceRecord(
        tab, tab.Form.TabTitle, RecordAddress.Of(Address, tab), !tab.IsPreview && tab.RecordId > 0, tab.Form,
        tab is { RecordId: 0, Form.HasUnsavedChanges: false }, waiting => Activate(tab, waiting), () => _view.Release(tab)))];

    private void Activate(RecordTab<TForm> tab, int? waiting)
    {
        _view.Show(tab);
        if (waiting is { } id)
        {
            _view.OpenRecordOnLoad(id);
        }
    }

    public IUnsavedChangesScreen? Form => null;

    public bool IsDeleted(int id) => _view.Tabs.IsDeleted(id);

    public object ShowBlank(Func<object, bool> isTaken) => _view.ShowBlank(isTaken);

    public Func<bool>? MayAddTab { set => _view.MayAddTab = value; }

    public event Action? Changed
    {
        add => _view.Tabs.Changed += value;
        remove => _view.Tabs.Changed -= value;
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

    // A supplier is made inactive instead.
    public bool IsDeleted(int id) => false;

    public object? ShowBlank(Func<object, bool> isTaken) => null;

    public Func<bool>? MayAddTab
    {
        set { }
    }

    public event Action? Changed;

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e) => Changed?.Invoke();

    public void Dispose() => _state.PropertyChanged -= OnStateChanged;
}
