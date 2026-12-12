using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>Where a purchase is.</summary>
public enum PurchaseStep
{
    /// <summary>Raised; Upper Management approves it before it's ordered.</summary>
    ToApprove,

    /// <summary>Approved; the P&amp;W Officer places it.</summary>
    ToOrder,

    /// <summary>Placed with the supplier; received against on Receiving.</summary>
    Ordered,

    Declined,
}

/// <summary>
/// A purchase's rules (SOP-PRD-001, step 7, control C6): what a requirement's shortfall is bought as (whole buy units,
/// costed from RMS's buy price), its approval by Upper Management (never by whoever raised it) before it's ordered, and a
/// confirmed price above what was approved sending it back for approval rather than committing the money.
/// </summary>
public static class PurchaseRules
{
    public static PurchaseStep StepOf(Purchase purchase) => purchase switch
    {
        { OrderedAt: not null } => PurchaseStep.Ordered,
        { Approved: true } => PurchaseStep.ToOrder,
        { Approved: false } => PurchaseStep.Declined,
        _ => PurchaseStep.ToApprove,
    };

    public static string StepText(PurchaseStep step) => step switch
    {
        PurchaseStep.ToApprove => "To approve",
        PurchaseStep.ToOrder => "To order",
        PurchaseStep.Ordered => "Ordered",
        _ => "Declined",
    };

    /// <summary>
    /// A purchase's lines for a requirement's shortfall: each short material not on a purchase yet, rounded up to whole buy
    /// units where RMS gives one (3 bags for 52 kg of 25 kg bags), with its estimated cost.
    /// </summary>
    public static IReadOnlyList<PurchaseLine> Drafts(MaterialRequirement requirement, IReadOnlyDictionary<int, StockMaterial> materials) =>
    [
        .. requirement.Lines
            .Where(l => l.PurchaseNumber is null && MaterialRequirementRules.ShortfallOf(l) > 0m)
            .Select((l, i) =>
            {
                var shortfall = MaterialRequirementRules.ShortfallOf(l)!.Value;
                var material = materials.GetValueOrDefault(l.RmsMaterialId);
                if (material is not { BuyUnit: { } unit, GramsPerBuyUnit: > 1m } bought)
                {
                    return new PurchaseLine
                    {
                        SortOrder = i, RmsMaterialId = l.RmsMaterialId, MaterialName = l.MaterialName, Grams = shortfall,
                        BuyText = StockRules.BuyText(shortfall, null, 1m),
                        EstimatedCost = null,
                    };
                }

                var units = RecipeScalingRules.UnitsToBuy(shortfall, bought.GramsPerBuyUnit);
                return new PurchaseLine
                {
                    SortOrder = i, RmsMaterialId = l.RmsMaterialId, MaterialName = l.MaterialName, Grams = units * bought.GramsPerBuyUnit,
                    BuyText = StockRules.BuyText(units * bought.GramsPerBuyUnit, unit, bought.GramsPerBuyUnit),
                    EstimatedCost = bought.BuyPrice is { } price ? units * price : null,
                };
            }),
    ];

    /// <summary>A purchase before it's raised: a supplier, lines, and a date it must arrive by that's not before it's raised.</summary>
    public static void EnsureValid(Purchase purchase)
    {
        purchase.Supplier = purchase.Supplier.Trim();
        if (purchase.Supplier.Length == 0)
        {
            throw new BusinessRuleException("Name the supplier it's to be bought from.");
        }

        if (purchase.Supplier.Length > Purchase.TextMaxLength)
        {
            throw new BusinessRuleException($"Keep the supplier's name to {Purchase.TextMaxLength} characters.");
        }

        if (purchase.Lines.Count == 0)
        {
            throw new BusinessRuleException("There's nothing short to buy: every short material is on a purchase already, or nothing's short.");
        }

        if (purchase.NeededBy < DateOnly.FromDateTime(purchase.RaisedAt))
        {
            throw new BusinessRuleException("The date it must arrive by has passed: give a date from today on.");
        }
    }

    /// <summary>Refuses a decision on a purchase not awaiting one, by whoever raised it, or a decline with no reason.</summary>
    public static void EnsureCanDecide(Purchase purchase, bool approved, string decidedBy, string? reason)
    {
        if (StepOf(purchase) != PurchaseStep.ToApprove)
        {
            throw new BusinessRuleException($"{purchase.Number} is {StepText(StepOf(purchase)).ToLowerInvariant()}, so it isn't for approval now.");
        }

        if (string.Equals(decidedBy.Trim(), purchase.RaisedBy, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessRuleException($"{decidedBy.Trim()} raised {purchase.Number}, so someone else in Upper Management approves it.");
        }

        if (!approved && string.IsNullOrWhiteSpace(reason))
        {
            throw new BusinessRuleException("Say why it's declined, for the P&W Officer and the Production Planner.");
        }
    }

    public static void EnsureCanOrder(Purchase purchase, decimal confirmedCost)
    {
        if (StepOf(purchase) != PurchaseStep.ToOrder)
        {
            throw new BusinessRuleException($"{purchase.Number} is {StepText(StepOf(purchase)).ToLowerInvariant()}: only an approved purchase is placed.");
        }

        if (confirmedCost < 0m)
        {
            throw new BusinessRuleException("The confirmed price can't be below 0.");
        }
    }

    /// <summary>Whether the supplier's price is above what Upper Management approved, which sends it back to them.</summary>
    public static bool IsAboveApproved(Purchase purchase, decimal confirmedCost) => confirmedCost > purchase.EstimatedCost;

    /// <summary>"3,750.00": a cost as the screens show money.</summary>
    public static string Money(decimal? cost) => cost is { } c ? c.ToString("#,0.00", CultureInfo.CurrentCulture) : string.Empty;
}
