namespace TinapayanMMS.Presentation.Printing;

/// <summary>
/// A printout: a form's slip, a count sheet, or a Reports table as it's shown. Its cells are already text, as the screen
/// shows them. It prints on A4 with the shop's name at the top, its pages worked out as it's drawn (app.js), a table that
/// goes on carrying its headings to the next page.
/// </summary>
/// <param name="Title">What it is: "Receiving Report RR-2026-0001", "Stock on Hand".</param>
/// <param name="Lines">Lines under the title: what it shows, how many rows.</param>
/// <param name="Fields">The form's particulars, two to a row: its supplier, its days, who raised it.</param>
/// <param name="Tables">The tables, one under another.</param>
/// <param name="Signatures">The lines to sign at its foot: "Received by", "Approved by"; none for a report.</param>
/// <param name="PrintedAt">When it was prepared, which the page says.</param>
public sealed record Printout(
    string Title, IReadOnlyList<string> Lines, IReadOnlyList<PrintedField> Fields, IReadOnlyList<PrintedTable> Tables, IReadOnlyList<string> Signatures,
    DateTime PrintedAt)
{
    /// <summary>Why it isn't final ("a draft, not yet posted"), marked across the page; null for a form that's final.</summary>
    public string? DraftNote { get; init; }

    /// <summary>The file a PDF of it is offered under: its title, made safe for a file's name.</summary>
    public string FileName => string.Concat($"{Title} {PrintedAt:yyyy-MM-dd}".Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)) + ".pdf";
}

/// <summary>One of a form's particulars: "Supplier: Mills Co".</summary>
public sealed record PrintedField(string Label, string Value);

/// <summary>One table of a <see cref="Printout"/>: a heading over it (null for none), its columns, its rows and a total row.</summary>
public sealed record PrintedTable(string? Heading, IReadOnlyList<PrintedColumn> Columns, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    /// <summary>A last row in bold, printed once after the others; null for none.</summary>
    public IReadOnlyList<string>? Total { get; init; }

    /// <summary>A line under the table; null for none.</summary>
    public string? Note { get; init; }
}

/// <summary>A column of a <see cref="PrintedTable"/>: its heading, whether it's a figure, set at the right, and whether its cells keep to one line.</summary>
public sealed record PrintedColumn(string Header, bool IsNumber = false, bool KeepsToOneLine = false);
