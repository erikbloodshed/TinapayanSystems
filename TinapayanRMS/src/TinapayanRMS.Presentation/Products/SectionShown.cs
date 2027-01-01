namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// The sub-recipe a product's section form was last drawn with, for its tables to start at their first line when another
/// takes its place, and to stay where they were scrolled when the same one is drawn again. A section's key alone doesn't say:
/// a new one's changes as it's added and as it's first saved, while its lines are still being typed.
/// </summary>
public sealed class SectionShown
{
    private (int Recipe, long? Key, int SubRecipeId, int? Source)? _shown;
    private HashSet<long> _keys = [];

    /// <summary>Whether <paramref name="form"/> shows another section, or another product's, than when this was last asked; true the first time.</summary>
    public bool IsAnother(ProductForm form)
    {
        var usageForm = form.UsageForm;
        var section = usageForm.EditingUsage;
        (int Recipe, long? Key, int SubRecipeId, int? Source) now =
            (usageForm.RecipesShown, section?.Key, section?.SubRecipeId ?? 0, section is null ? usageForm.EditingUsageSource?.Key : null);
        HashSet<long> keys = [.. form.Recipe.UsageEdits.Select(u => u.Key)];
        var isAnother = _shown is not { } before || before.Recipe != now.Recipe || (before.Key == now.Key
            ? before.Source != now.Source || (before.SubRecipeId != now.SubRecipeId && before.SubRecipeId > 0 && now.SubRecipeId > 0) // linked to another
            : !IsNewOneKept(before.Key, before.SubRecipeId, now.Key, keys));
        _shown = now;
        _keys = keys;
        return isAnother;
    }

    // One not saved yet, under the key it has now that it's in the recipe, or saved: a key the recipe didn't have, in place of its own.
    private bool IsNewOneKept(long? left, int leftId, long? key, HashSet<long> keys) =>
        leftId == 0 && key is { } now && !_keys.Contains(now) && !(left is { } before && keys.Contains(before));
}
