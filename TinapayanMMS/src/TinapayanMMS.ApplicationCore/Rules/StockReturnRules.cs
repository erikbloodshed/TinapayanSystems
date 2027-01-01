using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// A return as it's kept (docs/adr/0050): to a supplier, out of stock, from what came in on its purchase orders; or to
/// storage, into stock, from what its department's material transfers took. Saved as a draft; Return settles its lines
/// with stock and locks it, until Reopen.
/// </summary>
public static class StockReturnRules
{
    /// <summary>Whether it can be saved or returned: a draft, never returned or reopened.</summary>
    public static bool CanEdit(ReturnStatus status) => status == ReturnStatus.Draft;

    /// <summary>Whether Reopen applies: returned, so locked.</summary>
    public static bool CanReopen(ReturnStatus status) => status == ReturnStatus.Returned;

    /// <summary>Which way it goes, as its form and list say it.</summary>
    public static string Words(ReturnDirection direction) => direction == ReturnDirection.ToSupplier ? "To Supplier" : "To Storage";

    /// <summary>
    /// Trims and checks <paramref name="stockReturn"/>'s header and its lines that aren't removed, in order: each names one
    /// of <paramref name="sources"/> (by id), its item and whether it moves stock taken from it, how much in standard units,
    /// above 0, a place, and a day. A line naming a source no longer offered keeps the item it was saved with in
    /// <paramref name="saved"/>, so a return already made can still be corrected.
    /// </summary>
    public static void Normalize(
        StockReturn stockReturn, IReadOnlyDictionary<int, ReturnSource> sources, IReadOnlyDictionary<int, StockReturnLine>? saved = null)
    {
        ArgumentNullException.ThrowIfNull(stockReturn);
        ArgumentNullException.ThrowIfNull(sources);
        stockReturn.Reference = TextRules.Optional(stockReturn.Reference, StockReturn.ReferenceMaxLength, "the reference");
        stockReturn.Remarks = TextRules.Optional(stockReturn.Remarks, StockReturn.RemarksMaxLength, "the remarks");
        var toSupplier = stockReturn.Direction == ReturnDirection.ToSupplier;
        if (toSupplier)
        {
            stockReturn.DepartmentId = null;
        }
        else
        {
            stockReturn.SupplierId = null;
        }

        if (toSupplier ? stockReturn.SupplierId is not > 0 : stockReturn.DepartmentId is not > 0)
        {
            throw new BusinessRuleException(toSupplier ? "Select the supplier the goods are returned to." : "Select the department the materials are returned from.");
        }

        var lines = stockReturn.Lines.Where(l => !l.Removed).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var at = $"Line {i + 1}";
            var sourceId = (toSupplier ? line.ReceivedLineId : line.IssuedLineId) ?? 0;
            line.ReceivedLineId = toSupplier ? sourceId : null;
            line.IssuedLineId = toSupplier ? null : sourceId;
            var was = line.Id != 0 ? saved?.GetValueOrDefault(line.Id) : null;
            if (sources.TryGetValue(sourceId, out var source))
            {
                (line.ItemId, line.BringsStock) = (source.ItemId, source.BringsStock);
            }
            else if (was is not null && (toSupplier ? was.ReceivedLineId : was.IssuedLineId) == sourceId)
            {
                (line.ItemId, line.BringsStock) = (was.ItemId, was.BringsStock);
            }
            else
            {
                throw new BusinessRuleException(toSupplier
                    ? $"{at}: select what came in from the supplier that goes back."
                    : $"{at}: select what the department took that comes back.");
            }

            // Rounded first, so a quantity under the 4th decimal is refused rather than saved as 0.
            line.StandardQuantity = Math.Round(line.StandardQuantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
            if (line.StandardQuantity <= 0m || line.StandardQuantity > ItemRules.MaxQuantity)
            {
                throw new BusinessRuleException($"{at}: type how much {(toSupplier ? "goes" : "comes")} back, above 0.");
            }

            if (line.LocationId <= 0)
            {
                throw new BusinessRuleException(toSupplier ? $"{at}: select where it goes back from." : $"{at}: select where it comes back to.");
            }

            line.Sublocation = line.BringsStock ? LocationRules.StoredSublocation(line.Sublocation) : string.Empty;
            line.Reason = TextRules.Optional(line.Reason, StockReturnLine.ReasonMaxLength, $"why {at} goes back");
            line.SortOrder = i + 1;
        }

        var next = lines.Count;
        foreach (var removed in stockReturn.Lines.Where(l => l.Removed).OrderBy(l => l.SortOrder))
        {
            removed.SortOrder = ++next;
        }
    }

    /// <summary>
    /// Refuses a return that would take back more of a line than it moved (docs/adr/0050): what this return's lines say of
    /// each source, with what other returns have settled against it, never more than <see cref="ReturnSource.Quantity"/>.
    /// </summary>
    public static void EnsureWithin(StockReturn stockReturn, IReadOnlyDictionary<int, ReturnSource> sources, IReadOnlyList<ReturnedAgainst> against)
    {
        ArgumentNullException.ThrowIfNull(stockReturn);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(against);
        foreach (var bySource in stockReturn.Lines.Where(l => !l.Removed).GroupBy(SourceOf))
        {
            var typed = bySource.Sum(l => l.StandardQuantity);
            var others = against.Where(a => a.SourceLineId == bySource.Key && a.StockReturnId != stockReturn.Id).ToList();
            var source = sources.GetValueOrDefault(bySource.Key);
            var moved = source?.Quantity ?? 0m;
            if (typed + others.Sum(a => a.Quantity) > moved)
            {
                var left = Math.Max(0m, moved - others.Sum(a => a.Quantity));
                var where = source is null ? "its line" : source.FormNumber;
                var elsewhere = others.Count == 0 ? string.Empty : $", with what went on {string.Join(", ", others.Select(o => o.Number).Distinct().Order(StringComparer.Ordinal))}";
                throw new BusinessRuleException(
                    $"Line {bySource.First().SortOrder}: only {left.ToString("0.####", System.Globalization.CultureInfo.CurrentCulture)} of {where}'s line is left to take back{elsewhere}.");
            }
        }
    }

    /// <summary>
    /// Refuses a Receive tab that would take back what a return names (docs/adr/0050): a received line on a return can't be
    /// taken off, a line that has gone back keeps its item and never comes down to less than went back.
    /// </summary>
    public static void EnsureReceivedKept(IReadOnlyList<ReceivedLine> stored, IReadOnlyList<ReceivedLine> typed, IReadOnlyList<ReturnedAgainst> against)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(typed);
        ArgumentNullException.ThrowIfNull(against);
        foreach (var was in stored)
        {
            var on = against.Where(a => a.SourceLineId == was.Id).ToList();
            if (on.Count == 0)
            {
                continue;
            }

            var named = string.Join(", ", on.Select(a => a.Number).Distinct().Order(StringComparer.Ordinal));
            var back = on.Sum(a => a.Quantity);
            var now = typed.FirstOrDefault(l => l.Id == was.Id);
            if (now is null)
            {
                throw new BusinessRuleException($"What was received on line {was.SortOrder} is on {named}: remove it there first.");
            }

            if (back > 0m && now.ItemId != was.ItemId)
            {
                throw new BusinessRuleException($"Some of what was received on line {was.SortOrder} was returned on {named}, so its item stays.");
            }

            if (now.StandardQuantity < back)
            {
                throw new BusinessRuleException($"Line {was.SortOrder} cannot come down to less than was returned of it on {named}: lower the return first.");
            }
        }
    }

    /// <summary>The line a return's line takes back, a received line's or an issued line's id.</summary>
    public static int SourceOf(StockReturnLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.ReceivedLineId ?? line.IssuedLineId ?? 0;
    }
}
