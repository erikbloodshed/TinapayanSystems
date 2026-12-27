using System.Text;
using Tinapayan.Shared.Components.Controls;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Presentation.Printing;

namespace TinapayanMMS.Components.Pages.Reports;

/// <summary>What MMS makes of a report's table besides its workbook, as it's shown: every row its filters leave, in its order.</summary>
public static class ReportFiles
{
    /// <summary>Comma-separated values, each as its cell shows it, under the headings.</summary>
    public static byte[] Csv(this IReportTable table)
    {
        var lines = table.Cells().Prepend([.. table.Columns.Select(c => c.Title)]);
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(string.Concat(lines.Select(line => CsvFormat.Line(line) + "\n")))];
    }

    /// <summary>A printout, <paramref name="lines"/> and the number of rows under its title.</summary>
    public static Printout Printout(this IReportTable table, string title, IReadOnlyList<string> lines, DateTime printedAt)
    {
        var rows = table.Cells();
        var printed = new PrintedTable(null, [.. table.Columns.Select(c => new PrintedColumn(c.Title, c.IsNumber, KeepsToOneLine: c.Format == DateField.Format))], rows);
        return new Printout(title, [.. lines, rows.Count == 1 ? "1 row" : $"{rows.Count:N0} rows"], [], [printed], [], printedAt);
    }
}
