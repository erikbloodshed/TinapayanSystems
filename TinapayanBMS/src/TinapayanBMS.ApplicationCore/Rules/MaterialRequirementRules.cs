using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>A raw material a schedule needs, before it's saved on a requirement.</summary>
public sealed record RequirementDraft(int MaterialId, string Name, decimal Grams);

/// <summary>
/// The Material Requirement's rules (SOP-PRD-001, steps 5–6): what a schedule needs of each raw material, from its mixing
/// sheet (whole batches × the standard recipes, made ingredients down to what they're made of), and the shortfall once
/// both stores are counted.
/// </summary>
public static class MaterialRequirementRules
{
    /// <summary>The schedule's raw ingredients and their grams, by name: the purchase requisition's ingredients.</summary>
    public static IReadOnlyList<RequirementDraft> Drafts(PlanSheet sheet) =>
    [
        .. sheet.Requisition
            .Where(r => r.Type == "Ingredient" && r.Needed > 0m)
            .Select(r => new RequirementDraft(r.MaterialId, r.Name, r.Needed))
            .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase),
    ];

    /// <summary>Refuses a plan that isn't a Production Schedule with a production day.</summary>
    public static void EnsureCanWorkOut(SavedPlan plan)
    {
        if (plan.ScheduleNumber is null)
        {
            throw new BusinessRuleException($"{plan.Name} isn't a Production Schedule: a requirement is worked out for a plan made from orders, once it's saved.");
        }

        if (plan.MakeOn is null)
        {
            throw new BusinessRuleException($"{plan.ScheduleNumber} has no production day: give it its Make On first.");
        }
    }

    /// <summary>What neither store has, once both are counted; null before.</summary>
    public static decimal? ShortfallOf(MaterialRequirementLine line) =>
        line.PreWeighCounted is { } preWeigh && line.PrimaryCounted is { } primary ? Math.Max(0m, line.RequiredGrams - preWeigh - primary) : null;

    /// <summary>Whether a store's count differs from its cards' balance, to be raised on a Stock Adjustment Request.</summary>
    public static bool Differs(decimal? counted, decimal? card) => counted is { } c && card is { } k && c != k;

    /// <summary>Refuses a count with a line left blank or below 0: every line is counted, 0 when there's none.</summary>
    public static void EnsureCounted(MaterialRequirement requirement, IReadOnlyDictionary<int, decimal?> counts)
    {
        foreach (var line in requirement.Lines)
        {
            if (!counts.TryGetValue(line.Id, out var counted) || counted is null)
            {
                throw new BusinessRuleException($"Count {line.MaterialName} too: type 0 when there's none in date on the production day.");
            }

            if (counted < 0m)
            {
                throw new BusinessRuleException($"{line.MaterialName}'s count can't be below 0.");
            }
        }
    }
}
