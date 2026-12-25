using System.Collections.ObjectModel;

namespace TinapayanMMS.Presentation.Shared;

/// <summary>A form's lines as its Save takes them.</summary>
internal static class FormLines
{
    /// <summary>
    /// A table's rows as Save takes them (an order's lines, a wastage report's): all but the blank ones at the bottom
    /// (Insert Line with no line picked, left as it is). One left blank between rows stays, so Save refuses it as
    /// "Line 2: pick the item." for the table's second row, rather than leave it out and number the rows under it one short.
    /// </summary>
    public static IEnumerable<T> ToSave<T>(this ObservableCollection<T> rows, Func<T, bool> isBlank)
    {
        var end = rows.Count;
        while (end > 0 && isBlank(rows[end - 1]))
        {
            end--;
        }

        return rows.Take(end);
    }
}
