namespace TinapayanBMS.ApplicationCore.Planning;

/// <summary>
/// Scaling a product's recipe to a number of sellable units, copied from TinapayanRMS's RecipeScalingRules (2026-10-31)
/// with what the plan uses of it: how many pieces that is, how many batches of each section make them, and how much of
/// each made ingredient's BOM goes into it.
/// </summary>
public static class RecipeScalingRules
{
    /// <summary>The places a batch ratio is rounded to before it's rounded up, as grams are stored: decimal noise, not a batch.</summary>
    private const int RatioDecimals = 4;

    /// <summary>The smallest part of a batch the plan makes when it's allowed half batches.</summary>
    public const decimal HalfBatch = 0.5m;

    /// <summary>The finished pieces <paramref name="units"/> sellable units hold: 20 boxes of 8 are 160 pieces.</summary>
    public static decimal PiecesFor(decimal units, int quantityRequired) => units * quantityRequired;

    /// <summary>
    /// The batches of a section <paramref name="pieces"/> take, not rounded: 160 pieces at 10 g from a 1,000 g batch are 1.6.
    /// Worked out from the figure that was typed (<paramref name="authoredField"/>), not the one worked out from it: 85
    /// pieces at a typed 60 g from 1,700 g is exactly 3 batches, where the worked-out yield, 28.3333…, would make it a hair
    /// over 3. The plan adds these up across the products sharing a batch before rounding up once. 0 for a section with no
    /// piece size yet, or a batch of nothing.
    /// </summary>
    public static decimal BatchRatio(decimal pieces, UsageAuthoredField authoredField, decimal authoredValue, decimal totalWeight)
    {
        if (pieces <= 0 || authoredValue <= 0 || totalWeight <= 0)
        {
            return 0m;
        }

        return authoredField switch
        {
            UsageAuthoredField.WeightPerPiece => pieces * authoredValue / totalWeight,
            UsageAuthoredField.Yield => pieces / authoredValue,
            _ => throw new ArgumentOutOfRangeException(nameof(authoredField)),
        };
    }

    /// <summary>
    /// <paramref name="ratio"/> rounded up to whole batches, after rounding off decimal noise (<see cref="RatioDecimals"/>
    /// places), so an exact 3 that comes out a hair over isn't 4. Anything at all needs one: a need too small to survive
    /// the noise rounding is still a need.
    /// </summary>
    public static decimal WholeBatches(decimal ratio) => ratio > 0m ? Math.Max(1m, Math.Ceiling(Math.Round(ratio, RatioDecimals, MidpointRounding.ToEven))) : 0m;

    /// <summary>
    /// <paramref name="ratio"/> rounded up to half batches, as <see cref="WholeBatches"/> rounds to whole ones (RMS,
    /// 2026-10-24, for the Production Plan's Half batches): 1.2 is 1.5 and 1.6 is 2. Anything at all needs half a batch.
    /// </summary>
    public static decimal HalfBatches(decimal ratio) =>
        ratio > 0m ? Math.Max(HalfBatch, Math.Ceiling(Math.Round(ratio, RatioDecimals, MidpointRounding.ToEven) / HalfBatch) * HalfBatch) : 0m;

    /// <summary><paramref name="ratio"/> rounded up to half batches when <paramref name="halfBatches"/>, or else to whole ones.</summary>
    public static decimal BatchesToMake(decimal ratio, bool halfBatches) => halfBatches ? HalfBatches(ratio) : WholeBatches(ratio);

    /// <summary>
    /// The whole purchase units to purchase for <paramref name="baseQuantity"/>: 30,000 g of flour in 25,000 g sacks is 2 sacks.
    /// Rounded up as batches are, so an exact multiple isn't one more, and 1 g of it is still a sack.
    /// </summary>
    public static decimal UnitsToBuy(decimal baseQuantity, decimal baseUnitsPerUnit) =>
        baseUnitsPerUnit > 0 ? WholeBatches(baseQuantity / baseUnitsPerUnit) : 0m;

    /// <summary>
    /// A made ingredient's BOM lines, scaled so they make <paramref name="requiredGrams"/> once its weight loss is taken:
    /// 1,200 g of a syrup made from 1,000 g of sugar and 500 g of water at 20% loss takes all 1,500 g. Exact, not rounded
    /// to whole batches. Lines that make nothing (no weight, or all of it lost) scale to 0.
    /// </summary>
    public static IReadOnlyList<decimal> ScaleBom(decimal requiredGrams, IReadOnlyList<decimal> lineGrams, decimal weightLossPercent)
    {
        var outputGrams = OutputGrams(lineGrams.Sum(), weightLossPercent);
        return outputGrams > 0
            ? [.. lineGrams.Select(g => g * requiredGrams / outputGrams)]
            : [.. lineGrams.Select(_ => 0m)];
    }

    /// <summary>What a made ingredient's BOM makes: what goes in, less its weight loss. 1,500 g at 20% makes 1,200 g (RMS's IngredientBomRules).</summary>
    public static decimal OutputGrams(decimal totalGrams, decimal weightLossPercent) => totalGrams * (1 - weightLossPercent / 100m);

    /// <summary>
    /// <paramref name="ingredientIds"/> in dependency order: each after every one of the others it's made from or linked
    /// to, however far down (RMS's IngredientCostGraph.InDependencyOrder). A dependency outside the set is left out, and a
    /// cycle is cut where it closes rather than looping.
    /// </summary>
    public static IReadOnlyList<int> InDependencyOrder(IEnumerable<int> ingredientIds, IReadOnlyDictionary<int, IReadOnlyList<int>> componentIdsByIngredientId)
    {
        var included = ingredientIds as IReadOnlySet<int> ?? ingredientIds.ToHashSet();
        var order = new List<int>();
        var visited = new HashSet<int>();
        var visiting = new HashSet<int>();

        void Visit(int ingredientId)
        {
            if (visited.Contains(ingredientId) || !visiting.Add(ingredientId))
            {
                return;
            }

            if (componentIdsByIngredientId.TryGetValue(ingredientId, out var components))
            {
                foreach (var componentId in components)
                {
                    if (included.Contains(componentId))
                    {
                        Visit(componentId);
                    }
                }
            }

            visited.Add(ingredientId);
            order.Add(ingredientId);
        }

        foreach (var ingredientId in included)
        {
            Visit(ingredientId);
        }

        return order;
    }
}
