using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>A mix on a schedule's mixing sheet, as its Batch Sheets need it.</summary>
/// <param name="Allergens">The allergens in its ingredients, by name (PlanningData.AllergensOf).</param>
/// <param name="RecipeVersion">The recipe versions of the products it's for: "Pandesal 40g v3".</param>
public sealed record MixToIssue(
    int SubAssemblyId,
    string Name,
    decimal Batches,
    string For,
    IReadOnlyList<int> ProductIds,
    IReadOnlyList<string>? Allergens = null,
    string RecipeVersion = "");

/// <summary>A made ingredient the schedule's mixes take, as its Batch Sheet needs it: what it's made from, and how much.</summary>
public sealed record PreparedToIssue(int IngredientId, int? SubAssemblyId, string Name, decimal Grams, IReadOnlyList<string>? Allergens = null);

/// <summary>An order on a schedule, as its Batch Sheets name it.</summary>
public sealed record OrderServed(string OrderNumber, IReadOnlyList<int> ProductIds);

/// <summary>
/// Batch Sheets (SOP-PRD-001, step 11): issued only from an approved Production Schedule, a sheet for each whole batch
/// of each mix on it, once for each revision. Nothing is weighed without an approved schedule. The mixes with no allergen
/// come first, so a plain batch is made before one with an allergen (the SOP's sequencing), and each sheet keeps the
/// allergens in its batch and its products' recipe versions as they were issued.
/// </summary>
public static class BatchSheetRules
{
    /// <summary>Refuses an issue from a schedule that isn't approved, of nothing, or of a revision whose sheets are issued already.</summary>
    public static void EnsureCanIssue(SavedPlan plan, IReadOnlyCollection<BatchSheet> drafts, bool issuedAlready)
    {
        if (plan.ScheduleNumber is null || plan.ApprovedAt is null)
        {
            throw new BusinessRuleException("Batch Sheets are issued from an approved Production Schedule: have it approved first.");
        }

        if (issuedAlready)
        {
            throw new BusinessRuleException(
                $"{plan.ScheduleNumber}'s Batch Sheets are issued already. Print them again; revise the schedule to issue new ones.");
        }

        if (drafts.Count == 0)
        {
            throw new BusinessRuleException("The schedule has no mixes to weigh, so there are no Batch Sheets to issue.");
        }
    }

    /// <summary>
    /// The sheets for a schedule's mixing sheet: one for each whole batch of each mix (a part batch rounds up), each naming
    /// the products it's for and the orders that take any of them, the plain mixes first; then one for each made ingredient
    /// the mixes take, for all the schedule's orders.
    /// </summary>
    public static IReadOnlyList<BatchSheet> Drafts(IEnumerable<MixToIssue> mixes, IEnumerable<PreparedToIssue> prepared, IReadOnlyList<OrderServed> orders) =>
    [
        .. mixes.OrderBy(m => m.Allergens is { Count: > 0 }).SelectMany(m =>
        {
            var count = (int)decimal.Ceiling(m.Batches);
            var served = string.Join(", ", orders.Where(o => o.ProductIds.Intersect(m.ProductIds).Any()).Select(o => o.OrderNumber));
            return Enumerable.Range(1, count).Select(b => new BatchSheet
            {
                RmsSubAssemblyId = m.SubAssemblyId,
                MixName = m.Name,
                BatchNumber = b,
                BatchCount = count,
                ForText = m.For,
                OrdersServed = served,
                Allergens = string.Join(", ", m.Allergens ?? []),
                RecipeVersion = m.RecipeVersion,
            });
        }),
        .. prepared.Select(p => new BatchSheet
        {
            RmsSubAssemblyId = p.SubAssemblyId,
            RmsIngredientId = p.IngredientId,
            MixName = p.Name,
            BatchNumber = 1,
            BatchCount = 1,
            ForText = string.Create(System.Globalization.CultureInfo.CurrentCulture, $"{p.Grams:#,0.#} g for the schedule's mixes"),
            OrdersServed = string.Join(", ", orders.Select(o => o.OrderNumber)),
            Allergens = string.Join(", ", p.Allergens ?? []),
        }),
    ];
}
