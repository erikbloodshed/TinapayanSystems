using System.Globalization;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Purchasing;

namespace TinapayanMMS.Presentation.MaterialTransfers;

/// <summary>What the transfer's lines cost, and what they come to (docs/adr/0061).</summary>
public sealed partial class MaterialTransferForm
{
    /// <summary>
    /// What one of a line's unit costs (docs/adr/0061): what it was transferred at, while it's still of its item, else what its
    /// item costs now. Null with no price known, and for one transferred before costs were kept.
    /// </summary>
    public decimal? UnitCostOf(TransferLineRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Item is not { } item || row.Unit is not { } unit)
        {
            return null;
        }

        var saved = SavedLineOf(row, item);
        if ((saved is not null && saved.UnitId == unit.Id && saved.UomFactor > 0m ? saved.UomFactor : ReceivedLineRow.FactorOf(item, unit.Id)) is not { } factor)
        {
            return null;
        }

        return SettledLineOf(row) is { SettledUnitCost: { } kept, SettledCostFactor: { } of } settled && settled.SettledItemId == item.Id ? CostRules.Rescale(kept, of, factor)
            : Status == MaterialTransferStatus.Draft && Choices.Costs.FirstOrDefault(c => c.ItemId == item.Id) is { } now ? CostRules.Rescale(now.Price, now.Factor, factor)
            : null;
    }

    /// <summary>What a line comes to; none while it has no quantity or no cost.</summary>
    public decimal? AmountOf(TransferLineRow row) => UnitCostOf(row) is { } cost && row.Quantity is { } quantity ? CostRules.Amount(quantity, cost) : null;

    /// <summary>What its lines come to, marked while some have no cost to add; none when no line has one.</summary>
    public string? TotalText
    {
        get
        {
            var amounts = Lines.Select(AmountOf).OfType<decimal>().ToList();
            return amounts.Count == 0 ? null : amounts.Sum().ToString("N2", CultureInfo.CurrentCulture) + (UncostedText is null ? string.Empty : " *");
        }
    }

    /// <summary>What the total leaves out: "* 2 lines without a cost"; none when it's all of them.</summary>
    public string? UncostedText => Lines.Count(l => l.Item is not null && UnitCostOf(l) is null) switch
    {
        0 => null,
        1 => "* 1 line without a cost",
        var several => $"* {several} lines without a cost",
    };
}
