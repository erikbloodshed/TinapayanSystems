using System.Globalization;
using TinapayanBMS.ApplicationCore.Rules;

namespace TinapayanBMS.Presentation.Batches;

/// <summary>
/// A kit sheet to print: a batch laid out in its kits for some batches, a table for each kit with a Weighed column, then,
/// for a saved batch, a table for each product's share with what it adds. As TinapayanRMS's KitSheet (2026-12-05).
/// </summary>
/// <param name="Title">"Sweet Dough + Ube Flavour", or a saved batch's name.</param>
/// <param name="Caption">"Dough · 3 batches · 5,370 g", what the sheet is for.</param>
/// <param name="Notes">What the sheet warns of: lines split into more than the recipe has, a product that's stopped using the mix.</param>
public sealed record KitSheet(string Title, string Caption, IReadOnlyList<KitSheetTable> Tables, IReadOnlyList<string> Notes, DateTime PrintedAt);

/// <summary>One table of a kit sheet: a kit, "Dry Kit · 1,234 g", or a product's share; <see cref="ShowsKit"/> for a share, whose lines name their kits.</summary>
public sealed record KitSheetTable(string Heading, IReadOnlyList<KitSheetLine> Lines, bool ShowsKit = false);

/// <summary>A line to weigh on a kit sheet, and the kit it goes in where the table shows it.</summary>
public sealed record KitSheetLine(string Ingredient, decimal Grams, string Kit = "");

/// <summary>A kit on the screen: its group, "Dry · 1,234 g", and its lines for the batches asked.</summary>
public sealed record KitSection(string Title, IReadOnlyList<WeighLine> Lines);

/// <summary>What the Batches screens show and print of the kits.</summary>
public static class KitSheets
{
    /// <summary>"3 batches", "1 batch", "2.5 batches".</summary>
    public static string BatchesText(decimal batches) =>
        batches == 1m ? "1 batch" : string.Create(CultureInfo.CurrentCulture, $"{batches:#,0.#} batches");

    /// <summary>"1,234.5 g".</summary>
    public static string Grams(decimal grams) => string.Create(CultureInfo.CurrentCulture, $"{grams:#,0.#} g");

    /// <summary>The kits as the screen shows them: "Dry · 1,234 g" over each one's lines.</summary>
    public static IReadOnlyList<KitSection> SectionsOf(BatchKits kits) =>
        [.. kits.Kits.Select(k => new KitSection($"{k.Group.Name} · {Grams(k.Lines.Sum(l => l.Grams))}", k.Lines))];

    /// <summary>The kits as the sheet prints them: a table for each, "Dry Kit · 1,234 g".</summary>
    public static IReadOnlyList<KitSheetTable> TablesOf(BatchKits kits) =>
        [.. kits.Kits.Select(k => new KitSheetTable($"{k.Group.Name} Kit · {Grams(k.Lines.Sum(l => l.Grams))}", [.. k.Lines.Select(l => new KitSheetLine(l.Ingredient, l.Grams))]))];
}
