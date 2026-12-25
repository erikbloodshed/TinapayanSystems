using System.Collections;
using System.Globalization;
using Syncfusion.Blazor.Grids;
using TinapayanMMS.Presentation.Printing;

namespace TinapayanMMS.Components.Printing;

/// <summary>
/// A Reports table as a printout, as it's shown, as its Export saves it: the columns showing, in their order, and the rows
/// its filters leave, in its sort (every one, where the grid's current view is only those drawn: Purchase Order Status draws
/// the ones in view), each cell in its column's format (TinapayanRMS's).
/// </summary>
public static class GridPrints
{
    public static async Task<Printout> PrintoutAsync<TRow>(SfGrid<TRow> grid, string title, IReadOnlyList<string> lines, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var columns = (await grid.GetColumnsAsync()).Where(c => c.Visible && !string.IsNullOrEmpty(c.Field)).ToList();
        var rows = ((IEnumerable)await grid.GetFilteredRecordsAsync()).Cast<TRow>().ToList();
        var properties = columns.Select(c => typeof(TRow).GetProperty(c.Field)).ToList();
        var table = new PrintedTable(
            null,
            [.. columns.Select(c => new PrintedColumn(c.HeaderText ?? c.Field, c.TextAlign == TextAlign.Right, c.Type is ColumnType.Date or ColumnType.DateOnly))],
            [.. rows.Select(row => (IReadOnlyList<string>)[.. columns.Select((c, i) => Cell(properties[i]?.GetValue(row), c.Format))])]);
        return new Printout(title, [.. lines, rows.Count == 1 ? "1 row" : $"{rows.Count:N0} rows"], [], [table], [], printedAt);
    }

    /// <summary>A value as its column shows it: in the column's format ("#,0.####", "MMM d, yyyy"), "Yes" for a true, nothing for null.</summary>
    public static string Cell(object? value, string? format) => value switch
    {
        null => "",
        bool flag => flag ? "Yes" : "",
        IFormattable formattable when !string.IsNullOrEmpty(format) => formattable.ToString(format, CultureInfo.CurrentCulture),
        _ => Convert.ToString(value, CultureInfo.CurrentCulture) ?? "",
    };
}
