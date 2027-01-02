using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>What a month's costs (MonthlyCost) can hold, and the costing percentages they come to.</summary>
public static class MonthlyCostRules
{
    /// <summary>"Nov 2026".</summary>
    public static string NameOf(DateOnly month) => month.ToString("MMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>The first day of <paramref name="day"/>'s month, which is how a month is kept.</summary>
    public static DateOnly MonthOf(DateOnly day) => new(day.Year, day.Month, 1);

    /// <summary>
    /// A month with a month to it, no amount negative, and every amount known while it's included: one left blank would
    /// count as nothing, and bring the percentages down without a word.
    /// </summary>
    public static void EnsureValid(MonthlyCost cost)
    {
        if (cost.Month == default)
        {
            throw new BusinessRuleException("Month is required.");
        }

        if (cost.Month.Day != 1)
        {
            throw new BusinessRuleException("A month is saved as its first day.");
        }

        if (cost.IngredientsUsed < 0 || cost.LaborCost < 0 || cost.OverheadCost < 0 || cost.AdministrativeCost < 0)
        {
            throw new BusinessRuleException($"The costs of {NameOf(cost.Month)} cannot be negative.");
        }

        if (cost.IsIncluded && !IsComplete(cost))
        {
            throw new BusinessRuleException($"Enter every cost of {NameOf(cost.Month)}, or clear its Include box.");
        }
    }

    /// <summary>
    /// The percentages that would have recovered <paramref name="months"/>' costs, or null with no ingredients to take them
    /// of. Each is the months' total cost over what their ingredients come to in the products' costing, so a larger month
    /// counts for more. Costing prices ingredients with their cost buffer (<paramref name="costBufferPercent"/>) and before
    /// wastage, while the books' ingredients are at what was paid and have the wastage
    /// (<paramref name="wastagePercent"/>) in them: ₱500,000 used, at 10% and 3%, is ₱533,980.58 in costing, and ₱150,000
    /// of labor 28.09% of it.
    /// </summary>
    public static OperatingCostPercents? Measure(IEnumerable<MonthlyCost> months, decimal costBufferPercent, decimal wastagePercent)
    {
        decimal ingredients = 0m, labor = 0m, overhead = 0m, administrative = 0m;
        foreach (var month in months)
        {
            ingredients += month.IngredientsUsed ?? 0m;
            labor += month.LaborCost ?? 0m;
            overhead += month.OverheadCost ?? 0m;
            administrative += month.AdministrativeCost ?? 0m;
        }

        if (ingredients <= 0m)
        {
            return null;
        }

        var costed = ingredients * (1 + costBufferPercent / 100m) / (1 + wastagePercent / 100m);
        return new(CostingRules.PercentOf(labor, costed), CostingRules.PercentOf(overhead, costed), CostingRules.PercentOf(administrative, costed));
    }

    /// <summary>Every amount is known, and there are ingredients to take the others' percentages of.</summary>
    public static bool IsComplete(MonthlyCost cost) =>
        cost is { IngredientsUsed: > 0m, LaborCost: not null, OverheadCost: not null, AdministrativeCost: not null };
}
