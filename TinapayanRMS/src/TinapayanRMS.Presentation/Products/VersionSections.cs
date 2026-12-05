using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Pricing;
using TinapayanRMS.UseCases.Products;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// A version's sections as History's Restore puts them into the form (ProductVersionHistory), as the recipe stands now.
/// A linked one is linked again as it is now, since Save never writes a version's lines into a sub-recipe others may
/// share; one the product owns now, its role made product-owned since, is the product's own, with its lines as they are
/// now, as a load turns it round (ProductRecipeDraft.RefreshRows); one of the product's own keeps its sub-recipe while
/// the product still owns it; and one deleted since comes back as a new section with the version's lines.
/// </summary>
internal static class VersionSections
{
    /// <summary>
    /// The sections, in the version's order and keyed as it had them, with the linked ones changed on Sub-Recipes since
    /// and the ones the product owns now, by name, for the screen's note.
    /// </summary>
    internal sealed record Restored(IReadOnlyList<ProductUsageEdit> Sections, IReadOnlyList<string> ChangedSinceLinks, IReadOnlyList<string> OwnNow);

    /// <summary>Whether <paramref name="section"/> links a sub-recipe that's still there, so it's put back from that, as it is now.</summary>
    internal static bool IsRelinked(VersionSection section, LinkedSections linkedNow) =>
        !section.IsOwn && linkedNow.SubRecipes.Any(s => s.Id == section.SubRecipeId);

    /// <param name="productId">The product the version is put back into.</param>
    /// <param name="linkedNow">What the version linked, as it is now: the sub-recipes still there, and their lines.</param>
    /// <param name="now">
    /// The recipe as the form has it: the sub-recipes the product owned as the form took it, and the kits its lines go in now,
    /// which a version doesn't keep (a kit is how a batch is laid out, not the recipe): a line put back from the version takes
    /// the kit its ingredient has in that section now.
    /// </param>
    /// <param name="sectionLabelOf">What a linked section goes by beside its role, from its sub-recipe's name.</param>
    internal static Restored Build(
        ProductVersionContent content,
        int productId,
        LinkedSections linkedNow,
        IReadOnlyDictionary<int, RawMaterial> ingredientsById,
        IReadOnlyList<SubRecipeRole> roles,
        ProductRecipeDraft now,
        Func<string, SubRecipeRole?, string?> sectionLabelOf)
    {
        var subRecipesNow = linkedNow.SubRecipes.ToDictionary(s => s.Id);
        var ownedNow = now.SavedOwnSectionIds;
        var kitsNow = KitsOf(now.UsageEdits);
        int? KitOf(int subRecipeId, int ingredientId) => kitsNow.GetValueOrDefault((subRecipeId, ingredientId));
        var linesNow = linkedNow.Lines.ToLookup(l => l.SubRecipeId);
        List<string> changedSinceLinks = [];
        List<string> ownNow = [];
        List<ProductUsageEdit> sections = [];
        foreach (var section in content.Sections)
        {
            if (IsRelinked(section, linkedNow))
            {
                var linked = subRecipesNow[section.SubRecipeId];
                var current = linesNow[linked.Id].ToList();
                var linkedRole = roles.FirstOrDefault(r => r.Id == linked.RoleId) ?? linked.Role;
                var lines = current.Select(l => new SectionLine(
                    ingredientsById.GetValueOrDefault(l.IngredientId) ?? l.Ingredient!, l.Grams, l.IsFormulaBase, l.AuthoredBakersPercent, l.KitId));

                if (linked.OwnerProductId == productId)
                {
                    // Its role was made product-owned since: the product owns it now, any add-ins it had merged into its
                    // lines then. Linked again, its first Save was refused as one the product took after it was opened.
                    ownNow.Add(linked.Name);
                    sections.Add(new ProductUsageEdit(
                        linked.Id, linkedRole, [.. lines], section.AuthoredField, section.AuthoredValue, linkedName: null, name: linked.SectionName));
                    continue;
                }

                if (!HasSameLines(current, section.Lines))
                {
                    changedSinceLinks.Add(linked.Name);
                }

                sections.Add(new ProductUsageEdit(
                    linked.Id,
                    linkedRole,
                    [.. lines],
                    section.AuthoredField,
                    section.AuthoredValue,
                    linked.Name,
                    [.. section.AddIns.Select(a => new SectionLine(ingredientsById[a.IngredientId], a.Grams, kitId: KitOf(linked.Id, a.IngredientId)))],
                    sectionLabelOf(linked.Name, linkedRole),
                    linkedOwner: PricedSection.LinkedOwnerOf(linked)));
                continue;
            }

            // The product's own, or a linked one deleted since: the version's lines, and a linked one's add-ins with them,
            // since a section of its own has none.
            var keepsId = section.IsOwn && ownedNow.Contains(section.SubRecipeId);
            sections.Add(new ProductUsageEdit(
                keepsId ? section.SubRecipeId : 0,
                roles.First(r => r.Id == section.Role.Id),
                [
                    .. section.Lines.Select(l => new SectionLine(ingredientsById[l.IngredientId], l.Grams, l.IsFormulaBase, l.AuthoredBakersPercent, KitOf(section.SubRecipeId, l.IngredientId))),
                    .. section.AddIns.Select(a => new SectionLine(ingredientsById[a.IngredientId], a.Grams, kitId: KitOf(section.SubRecipeId, a.IngredientId))),
                ],
                section.AuthoredField,
                section.AuthoredValue,
                linkedName: null,
                name: section.LabelIn(content.ProductName, content.Schema),
                isOwn: section.IsOwn && !keepsId));
        }

        return new Restored(ProductRecipeDraft.KeyedAsIn(sections, content.Sections, (sectionId, usedId) => KitOf(sectionId, -usedId)), changedSinceLinks, ownNow);
    }

    /// <summary>
    /// The kit each section's ingredient goes in, in the form now, by the section's sub-recipe and the ingredient; and each
    /// line that's another saved section, by the section's sub-recipe and the other's, negated.
    /// </summary>
    private static Dictionary<(int SubRecipeId, int IngredientId), int?> KitsOf(IEnumerable<ProductUsageEdit> sections)
    {
        Dictionary<(int, int), int?> kits = [];
        foreach (var section in sections)
        {
            foreach (var line in section.Lines.Concat(section.AddIns))
            {
                kits.TryAdd((section.SubRecipeId, line.Ingredient.Id), line.KitId);
            }

            foreach (var used in section.SectionLines.Where(l => l.Key > 0))
            {
                kits.TryAdd((section.SubRecipeId, -(int)used.Key), used.KitId);
            }
        }

        return kits;
    }

    /// <summary>Whether a sub-recipe's lines now are the ones a version saw: the same ingredients, grams and base ticks, in order.</summary>
    private static bool HasSameLines(List<SubRecipeLine> now, IReadOnlyList<VersionLine> then) =>
        now.Count == then.Count
        && now.Zip(then).All(pair =>
            pair.First.IngredientId == pair.Second.IngredientId
            && pair.First.Grams == pair.Second.Grams
            && pair.First.IsFormulaBase == pair.Second.IsFormulaBase);
}
