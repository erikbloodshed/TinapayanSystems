using Syncfusion.UI.Xaml.Grid;
using Syncfusion.UI.Xaml.Grid.Helpers;
using Syncfusion.UI.Xaml.ScrollAxis;

namespace TinapayanPreweigh.UI.Controls;

/// <summary>A grid's current cell, for the Vim keys: a grid without one is given one before a key moves or edits in it.</summary>
public static class GridCurrentCell
{
    /// <summary>
    /// Gives a grid without a current cell one: on the selected row, or else the first line, or else, in an empty table,
    /// the add row; in the first column. A list that selects whole rows (NavigationMode Row) is only given one on its
    /// selected row: picking a row there opens it in the screen's form, which a key mustn't do on its own. TinapayanRMS's
    /// GridKeyboardFocus.PlaceCurrentCell.
    /// </summary>
    public static void Place(SfDataGrid grid)
    {
        if (grid.SelectionController?.CurrentCellManager is not { } cells || cells.HasCurrentCell || grid.Columns.Count == 0)
        {
            return;
        }

        var selectedRow = grid.SelectedItem is { } selected ? grid.ResolveToRowIndex(selected) : -1;
        var row = selectedRow >= 0 || grid.NavigationMode == NavigationMode.Row
            ? selectedRow
            : grid.GetFirstDataRowIndex() is var first and >= 0
                ? first
                : grid.AddNewRowPosition != AddNewRowPosition.None ? grid.GetAddNewRowIndex() : -1;
        if (row < 0)
        {
            return;
        }

        grid.MoveCurrentCell(new RowColumnIndex(row, grid.GetFirstColumnIndex()), needToClearSelection: selectedRow < 0);
    }
}
