using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>An add-in of a product's share, and the kit (group) it's weighed into.</summary>
public sealed record KitLine(WeighLine Line, string Kit);

/// <summary>
/// A product's share of a saved batch: what it puts on top, at the grams its recipe states them per one batch of the mix
/// (the recipe weight), each with its kit; none for a product that adds nothing.
/// </summary>
public sealed record MemberShare(int ProductId, string Product, IReadOnlyList<KitLine> AddIns);

/// <summary>
/// A saved batch laid out for some batches: the mix's kits for the multiplier and the batches, each product's share, and
/// the products ticked that no longer use the mix (stale), which its next Save refuses.
/// </summary>
/// <param name="RecipeWeight">What one batch of the mix weighs: what the shares' grams are per.</param>
public sealed record SavedBatchLayout(BatchKits Kits, IReadOnlyList<MemberShare> Shares, IReadOnlyList<string> Stale, decimal RecipeWeight);

/// <summary>
/// A batch saved under a name (TinapayanRMS's ProductionBatchRules, 2026-12-07): one mix mixed at a multiple of itself,
/// and the products that share it, each in one saved batch of a mix at most. How much of the mix each product takes is for
/// the orders to say, so a share is stated per one batch of the mix.
/// </summary>
public static class SavedBatchRules
{
    /// <summary>The most a saved batch can be of its mix: a mixer's worth many times over.</summary>
    public const decimal MaxMultiplier = 100m;

    /// <summary>What a save checks: a name, a mix, a multiplier above 0 and at most <see cref="MaxMultiplier"/>, each product once.</summary>
    public static void EnsureValid(SavedBatch batch)
    {
        var name = batch.Name.Trim();
        if (name.Length == 0)
        {
            throw new BusinessRuleException("Give the batch a name.");
        }

        if (name.Length > SavedBatch.NameMaxLength)
        {
            throw new BusinessRuleException($"A batch's name can be at most {SavedBatch.NameMaxLength} characters.");
        }

        if (batch.RmsSubAssemblyId <= 0)
        {
            throw new BusinessRuleException("Select the mix the batch is made of.");
        }

        if (batch.Multiplier <= 0m || batch.Multiplier > MaxMultiplier)
        {
            throw new BusinessRuleException(string.Create(CultureInfo.CurrentCulture, $"A batch is more than 0 and at most {MaxMultiplier:0} of its mix."));
        }

        if (batch.Members.GroupBy(m => m.RmsProductId).Any(g => g.Count() > 1))
        {
            throw new BusinessRuleException("A product is in the batch only once.");
        }
    }

    /// <summary>Refuses a save while a product ticked no longer uses the mix, naming them.</summary>
    public static void EnsureNoneStale(IReadOnlyList<string> stale, string mixName)
    {
        if (StaleNote(stale, mixName) is { } note)
        {
            throw new BusinessRuleException(note + " Untick it, then save.");
        }
    }

    /// <summary>"Ube Bun no longer uses Sweet Dough."; null when none is stale.</summary>
    public static string? StaleNote(IReadOnlyList<string> stale, string mixName) => stale.Count switch
    {
        0 => null,
        1 => $"{stale[0]} no longer uses {mixName}.",
        _ => $"{string.Join(", ", stale.SkipLast(1))} and {stale[^1]} no longer use {mixName}.",
    };

    /// <summary>
    /// A saved batch of <paramref name="recipe"/> at <paramref name="multiplier"/>, laid out for <paramref name="batches"/>
    /// of it: the mix's lines times both, in their kits as the Mixes screen divides the mix; each of
    /// <paramref name="members"/> that uses the mix, with its add-ins and their kits; and those that don't, as stale.
    /// Refused unless the batches are whole or a half on top, and the multiplier is above 0.
    /// </summary>
    /// <param name="members">The products ticked, by id, with the name to say a stale one by.</param>
    public static SavedBatchLayout LayOut(
        BatchRecipe recipe,
        decimal multiplier,
        decimal batches,
        IReadOnlyList<(int ProductId, string Name)> members,
        MixDivider divider,
        IReadOnlyCollection<ComponentGroup> groups)
    {
        PackRules.BatchFractions(recipe.Name, batches);
        if (multiplier <= 0m || multiplier > MaxMultiplier)
        {
            throw new BusinessRuleException(string.Create(CultureInfo.CurrentCulture, $"A batch is more than 0 and at most {MaxMultiplier:0} of its mix."));
        }

        var scale = multiplier * batches;
        var division = divider.Divide(recipe.SubAssemblyId, recipe.Lines, 1m, groups);
        var kits = new BatchKits(
            [.. division.Groups.Select(g => new GroupedLines(g.Group, [.. g.Lines.Select(l => l with { Grams = l.Grams * scale })]))],
            WorksheetRules.OverSplitNote([(recipe.Name, division)]));
        var uses = recipe.Uses.ToDictionary(u => u.ProductId);
        var shares = new List<MemberShare>();
        var stale = new List<string>();
        foreach (var (productId, name) in members.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            if (uses.GetValueOrDefault(productId) is not { } use)
            {
                stale.Add(name);
                continue;
            }

            shares.Add(new MemberShare(
                productId,
                use.Product,
                [.. use.AddIns.Select(a => new KitLine(a, divider.GroupOfWhole(recipe.SubAssemblyId, a.IngredientId, groups)?.Name ?? string.Empty))]));
        }

        return new SavedBatchLayout(kits, shares, stale, recipe.RecipeWeight);
    }
}
