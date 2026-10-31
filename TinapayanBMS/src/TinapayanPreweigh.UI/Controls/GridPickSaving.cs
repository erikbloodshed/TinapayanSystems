using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Syncfusion.UI.Xaml.Grid;
using Syncfusion.UI.Xaml.Grid.Cells;

namespace TinapayanPreweigh.UI.Controls;

/// <summary>
/// Saves a pick from an SfDataGrid's GridComboBoxColumn as soon as it's made: the cell's list opens on the first click,
/// a pick ends the edit, which writes it to the row, and the row is handed to <c>Command</c>, which saves it (and does
/// nothing when the row is as it was). Set <c>controls:GridPickSaving.Command="{Binding PickGroupCommand}"</c> on a grid
/// whose picker columns are its only editable ones.
/// </summary>
public static class GridPickSaving
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(GridPickSaving), new PropertyMetadata(null, OnCommandChanged));

    public static ICommand? GetCommand(DependencyObject element) => (ICommand?)element.GetValue(CommandProperty);

    public static void SetCommand(DependencyObject element, ICommand? value) => element.SetValue(CommandProperty, value);

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not SfDataGrid grid)
        {
            return;
        }

        grid.CurrentCellBeginEdit -= OpenList;
        grid.CurrentCellDropDownSelectionChanged -= EndEditOnPick;
        grid.CurrentCellEndEdit -= Save;
        if (e.NewValue is not null)
        {
            grid.CurrentCellBeginEdit += OpenList;
            grid.CurrentCellDropDownSelectionChanged += EndEditOnPick;
            grid.CurrentCellEndEdit += Save;
        }
    }

    /// <summary>
    /// Opens the list at once rather than on a second click on its arrow. The column's own StaysOpenOnEdit does so only for
    /// a list that can be typed in. The cell's ComboBox is made after this event, so it's opened once the grid has made it.
    /// </summary>
    private static void OpenList(object? sender, CurrentCellBeginEditEventArgs e)
    {
        if (sender is not SfDataGrid grid)
        {
            return;
        }

        grid.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (grid.SelectionController.CurrentCellManager.CurrentCell is { IsEditing: true, Renderer: GridCellRendererBase renderer }
                && renderer.CurrentCellRendererElement is ComboBox list)
            {
                list.IsDropDownOpen = true;
            }
        });
    }

    private static void EndEditOnPick(object? sender, CurrentCellDropDownSelectionChangedEventArgs e) =>
        (sender as SfDataGrid)?.SelectionController.CurrentCellManager.EndEdit();

    /// <summary>The command shows its own failure (ViewModelBase.RunSafelyAsync), so nothing is thrown from here.</summary>
    private static void Save(object? sender, CurrentCellEndEditEventArgs e)
    {
        if (sender is SfDataGrid { CurrentItem: { } row } grid && GetCommand(grid) is { } command && command.CanExecute(row))
        {
            command.Execute(row);
        }
    }
}
