using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// A saved batch (<see cref="ProductionBatch"/>): a name, one recipe mixed at a multiple of itself, and the products and
/// made ingredients that share it, each in at most one saved batch of that recipe.
/// </summary>
public static class ProductionBatchRules
{
    public const int NameMaxLength = 100;

    public const string NameRequiredText = "A batch needs a name.";

    public static readonly string NameTooLongText = $"A batch's name can be at most {NameMaxLength} characters.";

    public const string MultiplierText = "Type how many of the recipe one batch is, more than 0.";

    public const string NoMembersText = "Tick at least one product or made ingredient to share the batch.";

    public const string RepeatedMemberText = "A product or made ingredient can only be in a batch once.";

    public const string OneMemberKindText = "Each of a batch's members is a product or a made ingredient, not both.";

    /// <summary>
    /// Refuses a batch that can't be saved: no name or too long a name, a multiplier of 0 or less, no members, a member
    /// twice, or one that's neither or both a product and a made ingredient. Whether each member uses the recipe, and isn't
    /// in another saved batch of it, is the repository's to check, against what's saved.
    /// </summary>
    public static void EnsureValid(string name, decimal multiplier, IReadOnlyList<ProductionBatchMember> members)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessRuleException(NameRequiredText);
        }

        if (name.Trim().Length > NameMaxLength)
        {
            throw new BusinessRuleException(NameTooLongText);
        }

        if (multiplier <= 0m)
        {
            throw new BusinessRuleException(MultiplierText);
        }

        if (members.Count == 0)
        {
            throw new BusinessRuleException(NoMembersText);
        }

        if (members.Any(m => m.ProductId is null == m.MadeIngredientId is null))
        {
            throw new BusinessRuleException(OneMemberKindText);
        }

        if (members.GroupBy(m => (m.ProductId, m.MadeIngredientId)).Any(g => g.Count() > 1))
        {
            throw new BusinessRuleException(RepeatedMemberText);
        }
    }

    /// <summary>
    /// A saved batch of <paramref name="recipe"/> at <paramref name="multiplier"/> laid out for <paramref name="count"/>
    /// batches: the recipe's lines, each times both, by kit; and each of <paramref name="members"/> with its extras, found
    /// among <paramref name="uses"/> by what uses the recipe (<see cref="BatchUse.Owner"/>), at the grams its recipe states
    /// them per one of the recipe, as how much of the base a member takes is the orders' to say. A member with no use of the
    /// recipe is stale. Refused for a count of none or fewer.
    /// </summary>
    public static ProductionBatchLayout LayOut(
        BatchSource recipe,
        decimal multiplier,
        IReadOnlyList<BatchMember> members,
        IEnumerable<BatchUse> uses,
        IEnumerable<Kit> kits,
        decimal count)
    {
        if (count <= 0m)
        {
            throw new BusinessRuleException("Type how many batches, more than 0.");
        }

        var useOf = uses
            .Where(u => u.SubRecipeId == recipe.SubRecipeId && u.Owner is not null)
            .GroupBy(u => u.Owner!)
            .ToDictionary(g => g.Key, g => g.First());
        var times = multiplier * count;
        return new ProductionBatchLayout(
            BatchRules.KitsOf(recipe.Lines.Select(l => new ScaledBatchLine(l, l.Grams * times)), l => l.Line.KitId, kits),
            recipe.Lines.Sum(l => l.Grams),
            [
                .. members.Select(m => useOf.TryGetValue(m.Owner, out var use)
                    ? new MemberShare(m.Owner, m.Name, use.Extras, IsStale: false)
                    : new MemberShare(m.Owner, m.Name, [], IsStale: true)),
            ]);
    }

    /// <summary>A packaging set refused as what a batch mixes.</summary>
    public static string PackagingSetText(string subRecipeName) =>
        $"{subRecipeName} is a packaging set. A batch mixes a recipe of ingredients.";

    /// <summary>A saved batch moved onto another recipe, refused: each member names the one it shares.</summary>
    public static string SubRecipeFixedText(string batchName) =>
        $"{batchName} is a batch of another recipe. Make a new batch for this one.";

    /// <summary>The name another saved batch has, refused.</summary>
    public static string NameTakenText(string name) => $"There's already a batch called {name}.";

    /// <summary>A member that doesn't use the batch's recipe (relinked since it was picked, say), refused.</summary>
    public static string NotUsedByText(string memberName, string subRecipeName) =>
        $"{memberName} doesn't use {subRecipeName} now. Untick it.";

    /// <summary>A member already in another saved batch of the recipe, refused: an order of it has to go to one batch.</summary>
    public static string HeldElsewhereText(string memberName, string otherBatchName) =>
        $"{memberName} is already in {otherBatchName}. Take it out there first.";

    /// <summary>
    /// A sub-recipe can't be deleted while a saved batch mixes it: <paramref name="batchNames"/> are theirs, by name.
    /// </summary>
    public static void EnsureNoneMadeOf(string subRecipeName, IReadOnlyList<string> batchNames)
    {
        if (batchNames.Count > 0)
        {
            var one = batchNames.Count == 1;
            throw new BusinessRuleException(
                $"{string.Join(", ", batchNames)} {(one ? "is a saved batch" : "are saved batches")} of {subRecipeName}, so it can't be deleted. "
                + $"On Batches' Saved tab, delete {(one ? "it" : "them")} first.");
        }
    }
}
