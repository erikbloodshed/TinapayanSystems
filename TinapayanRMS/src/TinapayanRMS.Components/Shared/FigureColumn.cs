using Tinapayan.Shared.Components.Controls;

namespace TinapayanRMS.Components.Shared;

/// <summary>
/// A figure's column of a table only to read (<see cref="LineColumn{TRow}"/>), at the right: on the screen, and so on paper, as
/// the app writes its kind of figure, and in Excel the number itself, to as many places.
/// </summary>
internal static class FigureColumn
{
    /// <summary>An amount or a percent. One with the title of another column of its table has a <paramref name="key"/> of its own.</summary>
    public static LineColumn<TRow> Money<TRow>(string title, Func<TRow, decimal?> figure, string? css = null, string? key = null)
        where TRow : class =>
        new(title, row => figure(row)) { Key = key ?? title, CssClass = css, IsNumber = true, Format = "N2", ExcelFormat = ExcelWorkbook.Money };

    /// <summary>A cost for a gram or a piece, which can be a small part of a centavo.</summary>
    public static LineColumn<TRow> Rate<TRow>(string title, Func<TRow, decimal?> figure)
        where TRow : class =>
        new(title, row => figure(row)) { IsNumber = true, Format = "N4", ExcelFormat = ExcelWorkbook.Rate };

    public static LineColumn<TRow> Count<TRow>(string title, Func<TRow, int?> count)
        where TRow : class =>
        new(title, row => count(row)) { CssClass = "col-count", IsNumber = true, Format = "N0", ExcelFormat = ExcelWorkbook.Whole };
}
