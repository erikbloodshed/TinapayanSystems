using System.ComponentModel;
using Tinapayan.Shared.Components.Workspace;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Presentation.Suppliers;

namespace TinapayanMMS.Components.Layout;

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
