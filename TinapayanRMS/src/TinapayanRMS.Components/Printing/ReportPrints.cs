using Tinapayan.Shared.Components.Controls;
using TinapayanRMS.Presentation.Printing;

namespace TinapayanRMS.Components.Printing;

/// <summary>
/// A report's table as a printout, as it's shown, as its Export to Excel saves it: the columns showing, and every row its
/// filters leave, in its order.
/// </summary>
public static class ReportPrints
{
    /// <summary>The printout, <paramref name="caption"/> and the number of rows under its title.</summary>
    public static TablePrintout Printout(this IReportTable table, string title, string caption, DateTime printedAt)
    {
        var rows = table.Cells();

        // A day keeps to one line, as a figure does.
        var printed = new PrintedTable(null, [.. table.Columns.Select(c => new PrintedColumn(c.Title, c.IsNumber, KeepsToOneLine: c.Format is not null && !c.IsNumber))], rows);
        return new TablePrintout(title, [caption, rows.Count == 1 ? "1 row" : $"{rows.Count:N0} rows"], [printed], printedAt);
    }
}
