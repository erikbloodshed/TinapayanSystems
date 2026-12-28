namespace TinapayanMMS.Components.Shared;

/// <summary>The table a form's Excel saves (FormToolbar): its lines, or its tab's that shows.</summary>
/// <param name="Of">What the table is of, which the file's name starts with: an item's name, an order's number.</param>
/// <param name="Title">The table's name: its sheet's, and the file's after <paramref name="Of"/>.</param>
/// <param name="Workbook">Its workbook, its sheet of the name given (LineGrid.Workbook).</param>
/// <param name="IsEmpty">Whether there's nothing to save.</param>
public sealed record ExcelTable(string Of, string Title, Func<string, byte[]> Workbook, bool IsEmpty)
{
    /// <summary>A tab with no table to save.</summary>
    public static readonly ExcelTable None = new(string.Empty, string.Empty, static _ => [], IsEmpty: true);
}
