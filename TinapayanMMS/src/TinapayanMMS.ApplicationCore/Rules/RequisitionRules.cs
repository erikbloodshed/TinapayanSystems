using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// A requisition as it's kept, and what each step allows (docs/adr/0024): typed in from the department's slip as it's
/// released, in one go (docs/adr/0041).
/// </summary>
public static class RequisitionRules
{
    /// <summary>
    /// The step one stored before releases went in one go reads as: submitted, approved or rejected, a draft to release.
    /// </summary>
    public static RequisitionStatus Now(RequisitionStatus stored) =>
        stored is RequisitionStatus.Submitted or RequisitionStatus.Approved or RequisitionStatus.Rejected ? RequisitionStatus.Draft : stored;

    /// <summary>Whether its lines can still change as typed: a draft.</summary>
    public static bool CanEditLines(RequisitionStatus status) => status == RequisitionStatus.Draft;

    /// <summary>Whether it can still be released: a draft, or one partly released from before.</summary>
    public static bool IsOpen(RequisitionStatus status) => status is RequisitionStatus.Draft or RequisitionStatus.PartlyReleased;

    /// <summary>What's still to be released on a line, in standard units.</summary>
    public static decimal Remaining(RequisitionLine line) => Math.Max(0m, line.StandardQuantity - line.ReleasedStandardQuantity);

    /// <summary>Trims and checks <paramref name="requisition"/>, its lines in order, as PurchaseOrderRules does an order's.</summary>
    public static void Normalize(Requisition requisition, IReadOnlyDictionary<int, ReceivingItem> items)
    {
        ArgumentNullException.ThrowIfNull(requisition);
        ArgumentNullException.ThrowIfNull(items);
        requisition.Remarks = TextRules.Optional(requisition.Remarks, Requisition.RemarksMaxLength, "the remarks");
        requisition.SlipNumber = TextRules.Optional(requisition.SlipNumber, Requisition.SlipNumberMaxLength, "the slip's number");
        if (requisition.DepartmentId <= 0)
        {
            throw new BusinessRuleException("Pick the department asking for it.");
        }

        if (requisition.IssueFromLocationId <= 0)
        {
            throw new BusinessRuleException("Pick where it's released from.");
        }

        if (requisition.NeededOn < requisition.RequestedOn)
        {
            throw new BusinessRuleException("It can't be needed before it's asked for.");
        }

        if (requisition.Lines.Count == 0)
        {
            throw new BusinessRuleException("A requisition needs a line: the item it asks for.");
        }

        for (var i = 0; i < requisition.Lines.Count; i++)
        {
            var line = requisition.Lines[i];
            var at = $"Line {i + 1}";
            line.SortOrder = i + 1;
            if (!items.TryGetValue(line.ItemId, out var item))
            {
                throw new BusinessRuleException($"{at}: pick the item.");
            }

            if (!item.FactorsByUnit.TryGetValue(line.UnitId, out var factor))
            {
                throw new BusinessRuleException($"{at}: {item.Name} isn't counted in that unit. Pick one of its own.");
            }

            if (line.Quantity <= 0m || line.Quantity > ItemRules.MaxQuantity)
            {
                throw new BusinessRuleException($"{at}: type how much {item.Name} is needed, above 0.");
            }

            line.Quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
            line.UomFactor = factor;
            line.StandardQuantity = UnitConversionRules.ToStandard(line.Quantity, factor);
        }

        if (requisition.Lines.GroupBy(l => l.ItemId).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new BusinessRuleException($"{items[twice.Key].Name} is on two lines. Put it on one.");
        }
    }
}
