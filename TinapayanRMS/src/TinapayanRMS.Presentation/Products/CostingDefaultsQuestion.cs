using System.Globalization;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// What the Products list's Apply Costing Defaults asks before it sets each product's labor, overhead and administrative
/// percentages to its category's costing defaults (CostingRules.DefaultOperatingCostsFor), its markup left as it is: the
/// percentages it sets, and when the products' categories come to different
/// ones, which categories take which; and what it then writes (<see cref="Plan"/>), from the same products and lists.
/// </summary>
public static class CostingDefaultsQuestion
{
    /// <summary>
    /// The question for <paramref name="products"/>, named as <paramref name="productNames"/>, with Settings'
    /// <paramref name="defaults"/> and <paramref name="categories"/> as read for it: "Set the costing of Pandesal to the
    /// costing defaults: labor 35%, …?", the Breads category's when it sets its own, or a line for each set of percentages
    /// their categories come to.
    /// </summary>
    public static string For(string productNames, IReadOnlyList<Product> products, CostingDefaults defaults, IReadOnlyList<ProductCategory> categories)
    {
        var categoriesById = categories.ToDictionary(c => c.Id);
        var sets = products
            .Select(p => p.CategoryId is { } id ? categoriesById.GetValueOrDefault(id) : null)
            .DistinctBy(c => c?.Id)
            .Select(category => (Category: category, Costing: CostingRules.DefaultOperatingCostsFor(defaults, category)))
            .GroupBy(c => Percentages(c.Costing))
            .Select(set => (Text: set.Key, Categories: set.Select(c => c.Category).ToList()))
            .OrderBy(set => set.Categories.Any(c => c is not null && CostingRules.SetsOwnOperatingCosts(c)) ? 0 : 1)
            .ThenBy(set => Label(set.Categories), StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        const string versions = "\n\nThe Markup Metric does not change. A version is recorded of each one this changes.";
        if (sets.Count == 1)
        {
            var own = sets[0].Categories.Where(c => c is not null && CostingRules.SetsOwnOperatingCosts(c)).ToList();
            var source = own.Count switch
            {
                0 => "the costing defaults",
                1 when sets[0].Categories.Count == 1 => $"the {own[0]!.Name} category's costing defaults",
                _ => "their categories' costing defaults",
            };
            return $"Set the costing of {productNames} to {source}: {sets[0].Text}?{versions}";
        }

        return $"Set the costing of {productNames} to their categories' costing defaults?\n\n"
            + string.Join("\n", sets.Select(set => $"{Label(set.Categories)}: {set.Text}."))
            + versions;
    }

    /// <summary>
    /// What Apply Costing Defaults writes, once the question is answered: each of <paramref name="products"/> with its
    /// category's costing defaults (CostingRules.DefaultOperatingCostsFor), as the question names them.
    /// </summary>
    public static IReadOnlyList<(int ProductId, OperatingCostPercents Costing)> Plan(
        IReadOnlyList<Product> products, CostingDefaults defaults, IReadOnlyList<ProductCategory> categories)
    {
        var categoriesById = categories.ToDictionary(c => c.Id);
        return [.. products.Select(p => (p.Id, CostingRules.DefaultOperatingCostsFor(defaults, p.CategoryId is { } id ? categoriesById.GetValueOrDefault(id) : null)))];
    }

    /// <summary>"labor 35%, overhead 25% and administrative 15%".</summary>
    private static string Percentages(OperatingCostPercents costing) => string.Create(
        CultureInfo.CurrentCulture,
        $"labor {costing.Labor:0.##}%, overhead {costing.Overhead:0.##}% and administrative {costing.Administrative:0.##}%");

    /// <summary>The categories taking one set, by name, "Uncategorized" for no category: "Breads, Cakes and Uncategorized".</summary>
    private static string Label(IReadOnlyList<ProductCategory?> categories)
    {
        List<string> names =
        [
            .. categories.OfType<ProductCategory>().Select(c => c.Name).Order(StringComparer.CurrentCultureIgnoreCase),
            .. categories.Any(c => c is null) ? ["Uncategorized"] : Array.Empty<string>(),
        ];
        return names.Count == 1 ? names[0] : $"{string.Join(", ", names[..^1])} and {names[^1]}";
    }
}
