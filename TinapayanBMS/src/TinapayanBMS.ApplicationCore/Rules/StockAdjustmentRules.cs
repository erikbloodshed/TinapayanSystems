using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>Where a Stock Adjustment Request is.</summary>
public enum AdjustmentStep
{
    /// <summary>Raised; the Production Planner investigates it.</summary>
    ToInvestigate,

    /// <summary>Its cause written; Upper Management decides.</summary>
    ToDecide,

    /// <summary>Approved; the custodian posts it to the card.</summary>
    ToPost,

    Posted,

    Declined,
}

/// <summary>
/// A Stock Adjustment Request's steps (SOP-PRD-001, section 7): raised by the custodian, investigated by the Production
/// Planner, decided by Upper Management, and posted by the custodian; nothing changes the card before it's approved, and
/// no one approves a request they raised or investigated.
/// </summary>
public static class StockAdjustmentRules
{
    public const int CauseMaxLength = 500;

    public static AdjustmentStep StepOf(StockAdjustment adjustment) => adjustment switch
    {
        { PostedAt: not null } => AdjustmentStep.Posted,
        { Approved: false } => AdjustmentStep.Declined,
        { Approved: true } => AdjustmentStep.ToPost,
        { InvestigatedAt: not null } => AdjustmentStep.ToDecide,
        _ => AdjustmentStep.ToInvestigate,
    };

    public static string StepText(AdjustmentStep step) => step switch
    {
        AdjustmentStep.ToInvestigate => "To investigate",
        AdjustmentStep.ToDecide => "To approve",
        AdjustmentStep.ToPost => "To post",
        AdjustmentStep.Posted => "Posted",
        _ => "Declined",
    };

    /// <summary>The grams the card is to change by: what was counted less what the card had.</summary>
    public static decimal DifferenceOf(StockAdjustment adjustment) => adjustment.CountedGrams - adjustment.CardGrams;

    public static void EnsureCanRaise(decimal cardGrams, decimal countedGrams)
    {
        if (countedGrams < 0m)
        {
            throw new BusinessRuleException("The count cannot be below 0.");
        }

        if (countedGrams == cardGrams)
        {
            throw new BusinessRuleException("The count is what the card has: there is nothing to adjust.");
        }
    }

    public static string TidyCause(string? cause)
    {
        var tidy = cause?.Trim() ?? string.Empty;
        if (tidy.Length == 0)
        {
            throw new BusinessRuleException("Record the cause found: a mistake in posting, a loss not recorded, a delivery not received, …");
        }

        return tidy.Length <= CauseMaxLength ? tidy : throw new BusinessRuleException($"Keep the cause to {CauseMaxLength} characters.");
    }

    public static void EnsureAt(StockAdjustment adjustment, AdjustmentStep step)
    {
        var at = StepOf(adjustment);
        if (at != step)
        {
            throw new BusinessRuleException($"{adjustment.Number} is {StepText(at).ToLowerInvariant()}, so that cannot be done to it now.");
        }
    }

    /// <summary>Refuses a decision by whoever raised or investigated the request.</summary>
    public static void EnsureCanDecide(StockAdjustment adjustment, string decidedBy)
    {
        EnsureAt(adjustment, AdjustmentStep.ToDecide);
        var name = decidedBy.Trim();
        if (string.Equals(name, adjustment.RaisedBy, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, adjustment.InvestigatedBy, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException($"{name} raised or investigated {adjustment.Number}, so another person in Upper Management decides it.");
        }
    }
}
