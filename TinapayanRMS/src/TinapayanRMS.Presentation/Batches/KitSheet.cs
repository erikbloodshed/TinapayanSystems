using System.Globalization;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Printing;

namespace TinapayanRMS.Presentation.Batches;

/// <summary>
/// A batch's kit sheet: what to weigh out ahead of mixing so many batches, a table for each kit, the batch's own last,
/// with a column to tick each line off as it's weighed.
/// </summary>
public static class KitSheet
{
    /// <summary>The sheet for <paramref name="count"/> batches of <paramref name="batch"/>, its lines in <paramref name="kits"/>.</summary>
    public static TablePrintout Of(Batch batch, IReadOnlyList<Kit> kits, decimal count, DateTime printedAt)
    {
        var title = count == 1m ? batch.Name : $"{batch.Name} × {BatchesState.CountText(count)}";
        List<string> lines =
        [
            $"{batch.SubRecipe.RoleName} · Batches · the kits for {BatchesState.CountText(count)} {(count == 1m ? "batch" : "batches")}",
            $"For {string.Join(", ", batch.UsedBy)}",
            .. WarningsOf(batch, kits),
        ];
        return new TablePrintout(
            title,
            lines,
            [
                .. BatchRules.Scaled(batch, kits, count).Select(kit => new PrintedTable(
                    NameOf(kit.Kit, batch),
                    [new("Ingredient"), new("Per Batch (g)", true), new("Total (g)", true), new("Weighed")],
                    [.. kit.Lines.Select(l => (IReadOnlyList<string>)[l.Line.Name, Grams(l.Line.Grams), Grams(l.Total), ""])])
                {
                    Total = ["Total", Grams(kit.Lines.Sum(l => l.Line.Grams)), Grams(kit.Lines.Sum(l => l.Total)), ""],
                }),
            ],
            printedAt);
    }

    /// <summary>
    /// The sheet for <paramref name="count"/> of the saved batch <paramref name="name"/>, <paramref name="multiplier"/> times
    /// <paramref name="recipe"/>, as <paramref name="layout"/> lays it out: a table for each kit of the base, then one for
    /// each member that puts something in on top, its lines per so much of the base taken.
    /// </summary>
    public static TablePrintout Of(string name, BatchSource recipe, decimal multiplier, ProductionBatchLayout layout, IReadOnlyList<Kit> kits, decimal count, DateTime printedAt)
    {
        var title = count == 1m ? name : $"{name} × {BatchesState.CountText(count)}";
        List<string> lines =
        [
            $"{recipe.RoleName} · Batches · {BatchesState.CountText(multiplier)} × {recipe.Name} a batch · the kits for {BatchesState.CountText(count)} {(count == 1m ? "batch" : "batches")}",
            $"For {string.Join(", ", layout.Shares.Select(s => s.Name))}",
            .. StaleWarningsOf(layout, recipe),
        ];
        string KitName(int? kitId) => NameOf(kits.FirstOrDefault(k => k.Id == kitId), recipe);
        return new TablePrintout(
            title,
            lines,
            [
                .. layout.Kits.Select(kit => new PrintedTable(
                    NameOf(kit.Kit, recipe),
                    [new("Ingredient"), new("Per Batch (g)", true), new("Total (g)", true), new("Weighed")],
                    [.. kit.Lines.Select(l => (IReadOnlyList<string>)[l.Line.Name, Grams(l.Total / count), Grams(l.Total), ""])])
                {
                    Total = ["Total", Grams(kit.Lines.Sum(l => l.Total) / count), Grams(kit.Lines.Sum(l => l.Total)), ""],
                }),
                .. layout.Shares.Where(s => s.Extras.Count > 0).Select(share => new PrintedTable(
                    $"{share.Name}: {ShareCaption(layout, recipe)}",
                    [new("Ingredient"), new("Grams", true), new("Kit"), new("Weighed")],
                    [.. share.Extras.Select(e => (IReadOnlyList<string>)[e.Name, Grams(e.Grams), KitName(e.KitId), ""])])),
            ],
            printedAt);
    }

    /// <summary>What a member's extras are stated against: "per 1,700.0 g of Sweet Dough taken".</summary>
    public static string ShareCaption(ProductionBatchLayout layout, BatchSource recipe) =>
        $"per {Grams(layout.RecipeWeight)} g of {recipe.Name} taken";

    /// <summary>Each member of a saved batch that no longer uses its recipe: "Pandesal doesn't use Sweet Dough now. Untick it and save."</summary>
    public static IReadOnlyList<string> StaleWarningsOf(ProductionBatchLayout layout, BatchSource recipe) =>
        [.. layout.Stale.Select(s => $"{s.Name} doesn't use {recipe.Name} now. Untick it and save.")];

    /// <summary>A kit's name: its own, or for the batch's own kit, the recipe's.</summary>
    public static string NameOf(Kit? kit, BatchSource recipe) => kit?.Name ?? recipe.Name;

    /// <summary>A kit's name: its own, or for the batch's own kit, the batch's sub-recipe's.</summary>
    public static string NameOf(Kit? kit, Batch? batch) => kit?.Name ?? batch?.SubRecipe.Name ?? "Own kit";

    /// <summary>
    /// Each line of <paramref name="batch"/> its products put in different kits, the kit it goes in and each kit picked
    /// for it: "Ube Flavour goes in Wet. Its products picked different kits: Ube Bun and Ube Pandesal Wet, Ube Roll Dry."
    /// </summary>
    public static IReadOnlyList<string> WarningsOf(Batch batch, IReadOnlyList<Kit> kits) =>
    [
        .. batch.Conflicts.Select(c =>
        {
            // A pick of a kit that isn't there is the batch's own, as BatchRules.Group takes it.
            string KitName(int? kitId) => NameOf(kits.FirstOrDefault(k => k.Id == kitId), batch);
            // The kit it goes in first, then the others, as its products came to them.
            var picks = c.Picks.GroupBy(p => KitName(p.KitId))
                .OrderBy(g => g.Key == KitName(c.KitId) ? 0 : 1)
                .Select(g => $"{string.Join(" and ", g.Select(p => p.UsedBy).Order(StringComparer.CurrentCultureIgnoreCase))} {g.Key}");
            return $"{c.Line} goes in {KitName(c.KitId)}. Its products picked different kits: {string.Join(", ", picks)}.";
        }),
    ];

    private static string Grams(decimal grams) => grams.ToString("N1", CultureInfo.CurrentCulture);
}
