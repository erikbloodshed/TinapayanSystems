using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// The Production Schedule (SOP-PRD-001, steps 5, 9 and 10): a plan made from accepted orders, in whole batches only,
/// approved by the Production Supervisor (control C8) before anything is transferred or weighed, by someone other than
/// the Production Planner who drafted it. Once approved, what it makes is fixed until it's revised, which takes the
/// approval away to be given again.
/// </summary>
public static class ScheduleRules
{
    /// <summary>The Production Schedule's series of numbers.</summary>
    public const string ScheduleSeries = "PS";

    /// <summary>The Batch Sheet's series of numbers.</summary>
    public const string BatchSheetSeries = "BS";

    /// <summary>"PS-2026-0001": a pre-numbered form's number (section 5).</summary>
    public static string FormNumber(string series, int year, int number) =>
        string.Create(CultureInfo.InvariantCulture, $"{series}-{year}-{number:0000}");

    /// <summary>Refuses a schedule in half batches: the SOP makes whole batches only, rounded up.</summary>
    public static void EnsureValid(SavedPlan plan)
    {
        if (plan.HalfBatches)
        {
            throw new BusinessRuleException("A plan made from orders is made in whole batches only: clear Half batches.");
        }

        if (plan.PreparedBy?.Trim().Length > ProductionOrder.NameMaxLength)
        {
            throw new BusinessRuleException($"Keep who prepared it to {ProductionOrder.NameMaxLength} characters.");
        }
    }

    /// <summary>
    /// Refuses an approval that isn't a separate person's (section 2: the Production Planner doesn't approve their own
    /// schedule), and one of a plan that isn't a schedule, or is approved already.
    /// </summary>
    public static void EnsureCanApprove(SavedPlan plan, string approvedBy)
    {
        if (plan.ScheduleNumber is null)
        {
            throw new BusinessRuleException("Only a plan made from orders is a Production Schedule to approve.");
        }

        if (plan.ApprovedAt is not null)
        {
            throw new BusinessRuleException($"{plan.ScheduleNumber} is approved already.");
        }

        if (string.IsNullOrWhiteSpace(plan.PreparedBy))
        {
            throw new BusinessRuleException("Specify who prepared the schedule, and save it, before it is approved.");
        }

        if (string.IsNullOrWhiteSpace(approvedBy))
        {
            throw new BusinessRuleException("Specify who approves the schedule: the Production Supervisor.");
        }

        if (approvedBy.Trim().Length > ProductionOrder.NameMaxLength)
        {
            throw new BusinessRuleException($"Keep who approves it to {ProductionOrder.NameMaxLength} characters.");
        }

        if (string.Equals(approvedBy.Trim(), plan.PreparedBy.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException(
                $"{approvedBy.Trim()} prepared the schedule, so another person approves it: the Production Supervisor, or the alternate appointed in writing.");
        }
    }

    /// <summary>Refuses Revise on a schedule that isn't approved: a draft is changed as it is.</summary>
    public static void EnsureCanRevise(SavedPlan plan)
    {
        if (plan.ApprovedAt is null)
        {
            throw new BusinessRuleException("Only an approved schedule is revised: a draft can be changed as it is.");
        }
    }

    /// <summary>
    /// Whether <paramref name="changed"/> changes what <paramref name="saved"/>, approved, makes: its day, batches, orders,
    /// or any line's product, units, shift or line or oven. What was made and left over, and the name, can still change.
    /// </summary>
    public static bool ChangesWhatsMade(SavedPlan saved, SavedPlan changed) =>
        saved.MakeOn != changed.MakeOn
        || saved.HalfBatches != changed.HalfBatches
        || !saved.Orders.Select(o => o.ProductionOrderId).Order().SequenceEqual(changed.Orders.Select(o => o.ProductionOrderId).Order())
        || !saved.Lines.OrderBy(l => l.SortOrder).Select(Made).SequenceEqual(changed.Lines.Select(Made));

    private static (int, decimal, string?, string?) Made(SavedPlanLine line) =>
        (line.ProductId, line.Units, Trimmed(line.Shift), Trimmed(line.LineOrOven));

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>One product's total across the accepted orders combined into a schedule (SOP-PRD-001, step 5).</summary>
public sealed record ConsolidatedLine(int ProductId, string ProductName, decimal Quantity);

/// <summary>
/// Combining accepted orders for the same day into one plan, as TinapayanSOC's consolidation did: each product's total
/// across the orders, in the order the products first come.
/// </summary>
public static class ConsolidationRules
{
    public static IReadOnlyList<ConsolidatedLine> Combine(IEnumerable<ProductionOrder> orders) =>
    [
        .. orders
            .SelectMany(o => o.Lines.OrderBy(l => l.SortOrder))
            .GroupBy(l => l.ProductId)
            .Select(g => new ConsolidatedLine(g.Key, g.First().ProductName, g.Sum(l => l.Quantity))),
    ];
}
