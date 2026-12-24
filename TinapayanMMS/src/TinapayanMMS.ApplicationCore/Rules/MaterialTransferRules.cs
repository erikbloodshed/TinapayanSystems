using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// A material transfer as it's kept (docs/adr/0050): saved as a draft; Transfer settles its lines with stock and locks it,
/// until Reopen.
/// </summary>
public static class MaterialTransferRules
{
    /// <summary>Whether it can be saved or transferred: a draft, never transferred or reopened.</summary>
    public static bool CanEdit(MaterialTransferStatus status) => status == MaterialTransferStatus.Draft;

    /// <summary>Whether Reopen applies: transferred, so locked.</summary>
    public static bool CanReopen(MaterialTransferStatus status) => status == MaterialTransferStatus.Transferred;

    /// <summary>What a transfer's step is, as its form and list say it.</summary>
    public static string Words(MaterialTransferStatus status) => status switch
    {
        MaterialTransferStatus.Transferred => "transferred",
        _ => "a draft",
    };

    /// <summary>
    /// Trims and checks <paramref name="transfer"/>'s header and its lines that aren't removed, in order, refusing with why:
    /// each line names an item, counts in one of its units, above 0, from a place, on a day. A line in
    /// <paramref name="saved"/> (by its id) still of its item and unit keeps the factor it was saved at, and whether it moves
    /// stock, whatever the item is now (docs/adr/0044, 0047); a line that moves no stock keeps no shelf.
    /// </summary>
    public static void Normalize(
        MaterialTransfer transfer, IReadOnlyDictionary<int, ReceivingItem> items, IReadOnlyDictionary<int, IssuedLine>? saved = null)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        ArgumentNullException.ThrowIfNull(items);
        transfer.SlipNumber = TextRules.Optional(transfer.SlipNumber, MaterialTransfer.SlipNumberMaxLength, "the slip's number");
        transfer.ReceivedBy = TextRules.Optional(transfer.ReceivedBy, MaterialTransfer.ReceivedByMaxLength, "who received it");
        transfer.Remarks = TextRules.Optional(transfer.Remarks, MaterialTransfer.RemarksMaxLength, "the remarks");
        if (transfer.DepartmentId <= 0)
        {
            throw new BusinessRuleException("Select the department the materials go to.");
        }

        if (transfer.LocationId <= 0)
        {
            throw new BusinessRuleException("Pick where the materials are taken from.");
        }

        var lines = transfer.Lines.Where(l => !l.Removed).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            Normalize(lines[i], items, $"Line {i + 1}", saved);
            lines[i].SortOrder = i + 1;
        }

        // A removed line keeps its place in no table: after the rest, as it was.
        var next = lines.Count;
        foreach (var removed in transfer.Lines.Where(l => l.Removed).OrderBy(l => l.SortOrder))
        {
            removed.SortOrder = ++next;
        }
    }

    private static void Normalize(IssuedLine line, IReadOnlyDictionary<int, ReceivingItem> items, string at, IReadOnlyDictionary<int, IssuedLine>? saved)
    {
        if (!items.TryGetValue(line.ItemId, out var item))
        {
            throw new BusinessRuleException($"{at}: select the item.");
        }

        var was = saved is not null && line.Id != 0 ? saved.GetValueOrDefault(line.Id) : null;
        var sameItem = was is not null && was.ItemId == line.ItemId;
        var factor =
            sameItem && was!.UnitId == line.UnitId
                ? was.UomFactor
                : item.FactorsByUnit.TryGetValue(line.UnitId, out var ofItem) ? ofItem
                : throw new BusinessRuleException($"{at}: {item.Name} isn't counted in that unit. Select one of its own.");

        // Rounded first, so a quantity under the 4th decimal, in its unit or the standard one, is refused rather than saved as 0.
        line.Quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        if (line.Quantity <= 0m || line.Quantity > ItemRules.MaxQuantity || UnitConversionRules.ToStandard(line.Quantity, factor) <= 0m)
        {
            throw new BusinessRuleException($"{at}: type how much of {item.Name} is transferred, above 0.");
        }

        if (line.LocationId <= 0)
        {
            throw new BusinessRuleException($"{at}: pick where {item.Name} is taken from.");
        }

        var stocks = sameItem ? was!.BringsStock : item.IsStocked;
        line.UomFactor = factor;
        line.StandardQuantity = UnitConversionRules.ToStandard(line.Quantity, factor);
        line.Sublocation = stocks ? LocationRules.StoredSublocation(line.Sublocation) : string.Empty;
        line.BringsStock = stocks;
    }

    /// <summary>
    /// Refuses a line that would leave less than has come back of it to storage (docs/adr/0050), or that has come back and
    /// now names another item, or is removed while a return names it: the return would bring back what never left. A line
    /// a return names but hasn't returned yet can't be taken off either: lower its return first.
    /// </summary>
    public static void EnsureReturnsKept(IEnumerable<IssuedLine> lines, IReadOnlyList<ReturnedAgainst> returns)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(returns);
        foreach (var line in lines.Where(l => l.Id != 0))
        {
            var against = returns.Where(r => r.SourceLineId == line.Id).ToList();
            if (against.Count == 0)
            {
                continue;
            }

            var named = string.Join(", ", against.Select(r => r.Number).Distinct().Order(StringComparer.Ordinal));
            var back = against.Sum(r => r.Quantity);
            if (line.Removed)
            {
                throw new BusinessRuleException($"Line {line.SortOrder} is on {named}: take it off there first.");
            }

            if (back > 0m && line.SettledItemId is { } item && item != line.ItemId)
            {
                throw new BusinessRuleException($"Line {line.SortOrder} has come back on {named}, so its item stays.");
            }

            if (line.StandardQuantity < back)
            {
                throw new BusinessRuleException($"Line {line.SortOrder} can't come down to less than came back of it on {named}: lower the return first.");
            }
        }
    }
}
