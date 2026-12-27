using TinapayanMMS.Presentation.Printing;

namespace TinapayanMMS.Components.Pages.Reports;

/// <summary>The table of the report showing, whatever its rows are: saved and printed as it's shown.</summary>
internal interface IReportTable
{
    /// <summary>An Excel workbook of one sheet, <paramref name="title"/>.</summary>
    byte[] Workbook(string title);

    /// <summary>Comma-separated values, each as its cell shows it, under the headings.</summary>
    byte[] Csv();

    /// <summary>A printout, <paramref name="lines"/> and the number of rows under its title.</summary>
    Printout Printout(string title, IReadOnlyList<string> lines, DateTime printedAt);
}
