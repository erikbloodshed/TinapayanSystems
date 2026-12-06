using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Presentation.Batches;

/// <summary>
/// What the Batches screen says as it moves a batch's lines to another kit (BatchesState.MoveAsync): whether a line is in
/// the kit already, the record an open form holds unsaved that refuses the move, the question before lines every use of
/// the batch puts in move for all of them, and what was done.
/// </summary>
public static class KitMoves
{
    /// <summary>
    /// Whether <paramref name="line"/> is in the kit <paramref name="kitId"/> already: every stored line it stands for is, so
    /// picking the kit an extra goes in, when its uses put it in others, still moves those.
    /// </summary>
    public static bool IsIn(BatchLine line, int? kitId) => line.Targets.Count == 0 ? line.KitId == kitId : line.Targets.All(t => t.KitIdAsRead == kitId);

    /// <summary>
    /// The first record of <paramref name="records"/> a form of <paramref name="views"/> holds with unsaved changes, as the
    /// move's refusal says it ("Ube Pandesal has changes you haven't saved on Products. …"); null when none does. Its Save
    /// would be refused after the move anyway, as saved since: refused before, the user knows why.
    /// </summary>
    public static string? HeldUnsaved(IEnumerable<IOpenForms> views, IReadOnlySet<RecordRef> records)
    {
        foreach (var view in views)
        {
            foreach (var form in view.OpenForms)
            {
                if (form is ITabForm { HasUnsavedChanges: true } tab && records.Contains(new RecordRef(view.Kind, tab.RecordId)))
                {
                    return $"{tab.TabTitle} has changes you haven't saved on {ScreenOf(view.Kind)}. Save or undo them there, then move the kit.";
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The question before <paramref name="shared"/>, lines every use of <paramref name="batch"/> puts in, move for all of
    /// them: "Put Ube Flavour in Dry for Ube Pandesal and Ube Roll?"
    /// </summary>
    public static string Question(IReadOnlyList<BatchLine> shared, Kit? kit, Batch batch) =>
        $"Put {Listed(shared.Select(l => l.Name))} in {KitName(kit, batch)} for {Listed(batch.UsedBy)}?";

    /// <summary>
    /// The kit <paramref name="typed"/> names, as <c>:move</c> takes it: a kit's whole name, case aside, or the only one
    /// starting so; "own" or the sub-recipe's name for the batch's own (null). <paramref name="error"/> says why none is.
    /// </summary>
    public static Kit? Named(string typed, IReadOnlyList<Kit> kits, Batch batch, out string? error)
    {
        error = null;
        var name = typed.Trim();
        if (kits.FirstOrDefault(k => string.Equals(k.Name, name, StringComparison.OrdinalIgnoreCase)) is { } kit)
        {
            return kit;
        }

        if (string.Equals(name, "own", StringComparison.OrdinalIgnoreCase) || string.Equals(name, batch.SubRecipe.Name, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        List<Kit> starting = [.. kits.Where(k => k.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase))];
        if (starting.Count == 1)
        {
            return starting[0];
        }

        error = starting.Count == 0
            ? $"No kit is named “{name}”. Type “own” for {KitName(null, batch)}."
            : $"“{name}” could be {Listed(starting.Select(k => k.Name), "or")}.";
        return null;
    }

    /// <summary>A kit as a move names it: "Dry", or the batch's own as "Sweet Dough's own kit".</summary>
    public static string KitName(Kit? kit, Batch batch) => kit?.Name ?? $"{batch.SubRecipe.Name}'s own kit";

    /// <summary>
    /// What a move of <paramref name="moved"/> to <paramref name="kit"/> did, from the kits <paramref name="kits"/> it was
    /// in: "Flour moved from Wet to Dry.", with the batches a sub-recipe's line moved in too when its sub-recipe makes more
    /// than <paramref name="batch"/> (counted among <paramref name="batches"/>), and the products for a line they all put in.
    /// </summary>
    public static string Said(IReadOnlyList<BatchLine> moved, Kit? kit, Batch batch, IEnumerable<Batch> batches, IReadOnlyList<Kit> kits)
    {
        var to = KitName(kit, batch);
        var subRecipeBatches = batches.Count(b => b.SubRecipe.SubRecipeId == batch.SubRecipe.SubRecipeId);
        var inEveryBatch = subRecipeBatches > 1 && moved.Any(l => l.Targets.Any(t => t.Kind == KitTargetKind.SubRecipeLine))
            ? $", in {batch.SubRecipe.Name}'s {subRecipeBatches} batches"
            : string.Empty;
        var forEveryUse = moved.Any(l => l.Targets.Count > 1) ? $" for {Listed(batch.UsedBy)}" : string.Empty;

        List<string> from = [.. moved.Select(l => KitName(kits.FirstOrDefault(k => k.Id == l.KitId), batch)).Distinct()];
        var fromKit = from.Count == 1 && moved.All(l => l.Targets.Select(t => t.KitIdAsRead).Distinct().Count() <= 1) ? $" from {from[0]}" : string.Empty;
        var what = moved.Count == 1 ? moved[0].Name : $"{moved.Count} lines";
        return $"{what} moved{fromKit} to {to}{inEveryBatch}{forEveryUse}.";
    }

    /// <summary>"Ube Pandesal", "Ube Pandesal and Ube Roll", "Ube Bun, Ube Pandesal and Ube Roll" (or "… or …").</summary>
    private static string Listed(IEnumerable<string> names, string conjunction = "and")
    {
        List<string> all = [.. names];
        return all.Count <= 1 ? string.Concat(all) : $"{string.Join(", ", all[..^1])} {conjunction} {all[^1]}";
    }

    private static string ScreenOf(RecordKind kind) => kind switch
    {
        RecordKind.Products => "Products",
        RecordKind.SubRecipes => "Sub-Recipes",
        RecordKind.ProductionBatches => "Batches",
        _ => "Raw Materials",
    };
}
