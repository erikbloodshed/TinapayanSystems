using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>
/// One move a line asks for as it's settled (docs/adr/0050): the item, how much in standard units and where, and which way:
/// <paramref name="Forward"/> is what the form does (a transfer takes stock out, a return to storage brings it in), its
/// reverse undoes what the line moved before.
/// </summary>
public sealed record SettleMove(ISettledLine Line, int ItemId, decimal Quantity, StockPlace Place, bool Forward);

/// <summary>
/// How a form whose stock moves only by its button (docs/adr/0050) brings its lines' stock up to what's typed: each line
/// posts the difference between what it last moved and what it says now, and then remembers what it says.
/// </summary>
public static class SettledLines
{
    /// <summary>Whether the line says something other than what it last moved, so its button has something to do.</summary>
    public static bool Waits(ISettledLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Removed
            ? line.SettledItemId is not null
            : line.SettledItemId != line.ItemId
                || line.SettledStandardQuantity != line.StandardQuantity
                || line.SettledBringsStock != line.BringsStock
                || !IsSamePlace(line);
    }

    /// <summary>The moves that bring <paramref name="lines"/> up to what they say, a removed line's taking back what it moved.</summary>
    public static IReadOnlyList<SettleMove> Plan(IEnumerable<ISettledLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        List<SettleMove> moves = [];
        foreach (var line in lines.Where(Waits))
        {
            var hadStock = line is { SettledItemId: not null, SettledLocationId: not null, SettledBringsStock: true, SettledStandardQuantity: > 0m };
            var hasStock = line is { Removed: false, BringsStock: true, StandardQuantity: > 0m };
            if (hadStock && hasStock && line.SettledItemId == line.ItemId && IsSamePlace(line))
            {
                var difference = line.StandardQuantity - line.SettledStandardQuantity;
                if (difference != 0m)
                {
                    moves.Add(new(line, line.ItemId, Math.Abs(difference), PlaceOf(line), difference > 0m));
                }

                continue;
            }

            if (hadStock)
            {
                moves.Add(new(line, line.SettledItemId!.Value, line.SettledStandardQuantity, new(line.SettledLocationId!.Value, line.SettledSublocation), false));
            }

            if (hasStock)
            {
                moves.Add(new(line, line.ItemId, line.StandardQuantity, PlaceOf(line), true));
            }
        }

        return moves;
    }

    /// <summary>The line, settled: what it says is what it has moved. A removed line is deleted by its form instead.</summary>
    public static void Settle(ISettledLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        line.SettledItemId = line.ItemId;
        line.SettledStandardQuantity = line.StandardQuantity;
        line.SettledLocationId = line.LocationId;
        line.SettledSublocation = line.Sublocation;
        line.SettledBringsStock = line.BringsStock;
    }

    /// <summary>Whether the line has ever moved anything, so its form can't be deleted.</summary>
    public static bool WasSettled(ISettledLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.SettledItemId is not null;
    }

    private static StockPlace PlaceOf(ISettledLine line) => new(line.LocationId, line.Sublocation);

    private static bool IsSamePlace(ISettledLine line) =>
        line.SettledLocationId == line.LocationId && string.Equals(line.SettledSublocation, line.Sublocation, StringComparison.OrdinalIgnoreCase);
}
