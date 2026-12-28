using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>An item's stock at a place, as the movements up to a moment leave it (docs/adr/0049).</summary>
public sealed record PlaceBalance(int ItemId, string Place, decimal Quantity);

/// <summary>A movement on an item's stock card: what came in or went out of the warehouse, and the item's balance after it.</summary>
public sealed record CardLine(ReportMovement Movement, decimal In, decimal Out, decimal Balance);

/// <summary>What a department took: transferred less returned to storage, in standard units.</summary>
public sealed record DepartmentUse(string Department, int ItemId, decimal Released, decimal Returned)
{
    public decimal Consumed => Released - Returned;
}

/// <summary>
/// The reports' figures, folded from the movement log, so a report as of any day reads what the stock was then
/// (docs/adr/0022): each movement takes its quantity from its From place and adds it to its To place.
/// </summary>
public static class ReportRules
{
    /// <summary>Every item at every place the movements leave stock at, by item, then by place.</summary>
    public static IReadOnlyList<PlaceBalance> OnHand(IEnumerable<ReportMovement> movements)
    {
        // Keyed by the place whatever its case (a sublocation is typed as it comes), named as it was first written.
        Dictionary<(int ItemId, string Place), (string Name, decimal Quantity)> balances = [];
        foreach (var m in movements)
        {
            if (m.From is { } from)
            {
                Add(balances, m, from, -m.Quantity);
            }

            if (m.To is { } to)
            {
                Add(balances, m, to, m.Quantity);
            }
        }

        return [.. balances.Values.Zip(balances.Keys)
            .Where(b => b.First.Quantity != 0m)
            .Select(b => new PlaceBalance(b.Second.ItemId, b.First.Name, b.First.Quantity))
            .OrderBy(b => b.ItemId).ThenBy(b => b.Place, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// An item's stock card from <paramref name="from"/>: the balance before it, then each movement since. A transfer moves
    /// stock within the warehouse, in at one place and out at another, so the balance stays as it was.
    /// </summary>
    public static (decimal Opening, IReadOnlyList<CardLine> Lines) Card(IEnumerable<ReportMovement> movements, DateTime from)
    {
        var balance = 0m;
        decimal? opening = null;
        List<CardLine> lines = [];
        foreach (var m in movements.OrderBy(m => m.OccurredAt))
        {
            if (m.OccurredAt >= from)
            {
                opening ??= balance;
            }

            var (into, outOf) = (m.From, m.To) switch
            {
                (null, _) => (m.Quantity, 0m),
                (_, null) => (0m, m.Quantity),
                _ => (0m, 0m),
            };
            balance += into - outOf;
            if (m.OccurredAt >= from)
            {
                lines.Add(new(m, into, outOf, balance));
            }
        }

        return (opening ?? balance, lines);
    }

    /// <summary>
    /// What each department took of each item: what its material transfers issued, less what came back to storage. A
    /// transfer or a return corrected after a Reopen (docs/adr/0050) posts its reversal under the same type, the other way,
    /// so it counts against what it corrects.
    /// </summary>
    public static IReadOnlyList<DepartmentUse> Consumption(IEnumerable<ReportMovement> movements) =>
        [.. movements
            .Where(m => m.Department is { Length: > 0 } && m.Type is StockMovementType.Release or StockMovementType.StoresReturn)
            .GroupBy(m => (Department: m.Department!.ToUpperInvariant(), m.ItemId))
            .Select(g => new DepartmentUse(
                g.First().Department!, g.Key.ItemId,
                g.Where(m => m.Type == StockMovementType.Release).Sum(m => m.To is null ? m.Quantity : -m.Quantity),
                g.Where(m => m.Type == StockMovementType.StoresReturn).Sum(m => m.From is null ? m.Quantity : -m.Quantity)))
            .OrderBy(u => u.Department, StringComparer.OrdinalIgnoreCase).ThenBy(u => u.ItemId)];

    /// <summary>
    /// What's still to come of a purchase order's line: what was ordered less what's come in, while the order is open
    /// (<see cref="PurchaseOrderRules.IsOpen"/>, its step as it reads now); nothing once it's completed or cancelled.
    /// </summary>
    public static decimal StillToCome(PurchaseOrderStatus status, decimal ordered, decimal received) =>
        PurchaseOrderRules.IsOpen(PurchaseOrderRules.Now(status))
            ? Math.Max(ordered - received, 0m)
            : 0m;

    /// <summary>What a movement was, as Movement History says it ("Return to storage").</summary>
    public static string Words(StockMovementType type) => type switch
    {
        StockMovementType.Release => "Issue",
        StockMovementType.SupplierReturn => "Return to supplier",
        StockMovementType.StoresReturn => "Return to storage",
        _ => type.ToString(),
    };

    /// <summary>
    /// A purchase order's step as Purchase Order Status says it ("Open", "Partly received"), as it reads now: "All received"
    /// when <paramref name="allIn"/> says everything ordered has come and it isn't completed yet.
    /// </summary>
    public static string Words(PurchaseOrderStatus status, bool allIn = false) => PurchaseOrderRules.Now(status) switch
    {
        PurchaseOrderStatus.Placed => "Open",
        PurchaseOrderStatus.PartlyReceived => allIn ? "All received" : "Partly received",
        PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort => "Completed",
        _ => status.ToString(),
    };

    /// <summary>Whether an item is low: it has a reorder point, and its stock on hand is at or below it.</summary>
    public static bool IsLow(decimal onHand, decimal? reorderPoint) => reorderPoint is { } point && onHand <= point;

    /// <summary>
    /// A quantity as a shelf is counted (docs/adr/0060): "3 sack + 7.5 kg" for 82.5 kg of an item counted by the 25 kg sack, the part
    /// there's none of left out; empty for one counted in its standard unit. Whole packs are whole though stock, kept to 4 decimals,
    /// is a little off them: 83.3333 kg is 5 of a sack of 16.666667.
    /// </summary>
    public static string InCountingUnit(decimal quantity, string? unit, decimal? factor, string standardUnit)
    {
        if (unit is null || factor is not { } worth || worth <= 0m)
        {
            return string.Empty;
        }

        // Each pack that came in by itself was rounded by itself; one worth no more than 4 decimals was never rounded.
        var nearest = Math.Round(quantity / worth, MidpointRounding.AwayFromZero);
        var rounding = Math.Round(worth, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero) == worth ? 0m : 0.00005m * Math.Abs(nearest);
        if (nearest != 0m && Math.Abs(quantity - (nearest * worth)) <= rounding)
        {
            return $"{Shown(nearest)} {unit}";
        }

        // Below 0, both parts are.
        var packs = decimal.Truncate(quantity / worth);
        var loose = Math.Round(quantity - (packs * worth), UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        var (packsText, looseText) = ($"{Shown(packs)} {unit}", $"{Shown(packs == 0m ? loose : Math.Abs(loose))} {standardUnit}");
        return loose == 0m ? packsText : packs == 0m ? looseText : $"{packsText} {(loose < 0m ? "-" : "+")} {looseText}";
    }

    private static string Shown(decimal value) => value.ToString("#,##0.####", System.Globalization.CultureInfo.InvariantCulture);

    // A place's name keyed as it's kept, whatever its capitals: "Warehouse/A1" and "warehouse/a1" are one place.
    private static void Add(Dictionary<(int, string), (string Name, decimal Quantity)> balances, ReportMovement m, string place, decimal change)
    {
        var key = (m.ItemId, place.ToUpperInvariant());
        var (name, quantity) = balances.GetValueOrDefault(key, (place, 0m));
        balances[key] = (name, quantity + change);
    }
}
