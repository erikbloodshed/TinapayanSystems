using System.Reactive.Linq;
using System.Windows.Controls;
using System.Windows.Threading;
using Syncfusion.UI.Xaml.Grid;
using Syncfusion.UI.Xaml.Grid.Cells;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Views;

/// <summary>The Mixes tab. A line's group is saved as soon as it's picked from the list.</summary>
public sealed partial class MixesView : UserControl
{
    private readonly MixesViewModel _viewModel;

    public MixesView(MixesViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
    }

    /// <summary>
    /// Opens a line's group list as soon as its cell is clicked, rather than on a second click on the arrow. The column's
    /// own StaysOpenOnEdit does so only for a list that can be typed in. The cell's ComboBox is made after this event, so
    /// it's opened once the grid has made it.
    /// </summary>
    private void LinesGrid_CurrentCellBeginEdit(object? sender, CurrentCellBeginEditEventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (LinesGrid.SelectionController.CurrentCellManager.CurrentCell is { IsEditing: true, Renderer: GridCellRendererBase renderer }
                && renderer.CurrentCellRendererElement is ComboBox list)
            {
                list.IsDropDownOpen = true;
            }
        });

    /// <summary>A pick from a line's list ends the edit, which writes it to the line and saves it (CurrentCellEndEdit).</summary>
    private void LinesGrid_CurrentCellDropDownSelectionChanged(object? sender, CurrentCellDropDownSelectionChangedEventArgs e) =>
        LinesGrid.SelectionController.CurrentCellManager.EndEdit();

    private void LinesGrid_CurrentCellEndEdit(object? sender, CurrentCellEndEditEventArgs e)
    {
        if (LinesGrid.CurrentItem is MixLineRow line)
        {
            // PickGroupCommand shows its own failure (RunSafelyAsync); the handler only keeps Execute from throwing it again.
            _viewModel.PickGroupCommand.Execute(line).Subscribe(_ => { }, _ => { });
        }
    }
}
