using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Reports;

/// <summary>An order behind a product's total: how many of the product it wants, and when and how it goes.</summary>
public sealed record ProductionOrderRow(
    int OrderId,
    string OrderNumber,
    string Customer,
    TimeOnly? NeededAt,
    Fulfillment Fulfillment,
    bool IsHandedOver,
    decimal Quantity);

/// <summary>
/// A product to make for a day: what the orders want of it all told (<see cref="Ordered"/>), what's been made so far
/// (<see cref="Produced"/>, typed on the report; <see cref="Version"/> is its count's, null for none yet), and the orders
/// behind it. A product not made here (no TinapayanRMS product: bought in) has no count.
/// </summary>
public sealed record ProductionProductRow(
    DateOnly Day,
    int ProductId,
    string Code,
    string Product,
    string Unit,
    bool IsMadeHere,
    decimal Ordered,
    decimal Produced,
    uint? Version,
    IReadOnlyList<ProductionOrderRow> Orders)
{
    /// <summary>What's left to make: the orders' total less what's made, none once that's reached.</summary>
    public decimal StillToMake => Math.Max(0m, Ordered - Produced);

    /// <summary>What's been made over the orders' total.</summary>
    public decimal Extra => Math.Max(0m, Produced - Ordered);
}

/// <summary>A day's products to make, the ones made here first, then the ones bought in.</summary>
public sealed record ProductionDay(DateOnly Day, IReadOnlyList<ProductionProductRow> Made, IReadOnlyList<ProductionProductRow> NotMade);

/// <summary>The Production report over a period: the days with orders needed on them, or anything made for them.</summary>
public sealed record ProductionReport(DateOnly From, DateOnly To, IReadOnlyList<ProductionDay> Days)
{
    public static ProductionReport Empty(DateOnly from, DateOnly to) => new(from, to, []);
}

/// <summary>
/// Works the Reports screen's Production report out of the orders to make (confirmed, or completed: made and handed over)
/// and what's been made for them: each day's orders added up product by product, by the day they're needed on, each
/// product's total with the orders behind it, and what's been made of it so far. A product is added up in each unit its
/// lines were saved in, never across two. Drafts and cancelled orders aren't counted.
/// </summary>
public static class ProductionReports
{
    /// <summary>The most a count of what's been made takes.</summary>
    public const decimal MaxProduced = 99_999_999m;

    /// <summary>What's made is from 0 (none yet) to <see cref="MaxProduced"/>; more than ordered is extra, and allowed.</summary>
    public static void EnsureProduced(decimal produced)
    {
        if (produced < 0m || produced > MaxProduced)
        {
            throw new BusinessRuleException($"What's made must be from 0 to {MaxProduced:#,0}.");
        }
    }

    /// <summary>A count typed over one changed or added on another PC since the report was read: refused, naming <paramref name="name"/>.</summary>
    public static SavedSinceException CountedSince(string name, Exception? innerException = null) =>
        new($"Someone else typed what's made of {name} since you ran the report, so yours wasn't saved. The report shows "
            + "theirs now: type yours again if it's still right.", innerException ?? new InvalidOperationException(name));

    public static ProductionReport Of(IReadOnlyList<SalesOrder> orders, IReadOnlyList<ProductionCount> counts, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(counts);
        var toMake = orders.Where(o => IsToMake(o.Status) && o.NeededOn >= from && o.NeededOn <= to).ToList();
        var inPeriod = counts.Where(c => c.Day >= from && c.Day <= to).ToList();
        var days = toMake.Select(o => o.NeededOn).Concat(inPeriod.Where(c => c.Produced != 0m).Select(c => c.Day)).Distinct().Order();
        return new ProductionReport(from, to, [.. days.Select(day => DayOf(day, toMake.Where(o => o.NeededOn == day), inPeriod.Where(c => c.Day == day)))]);
    }

    /// <summary>An order whose products are made for it: a confirmed one, or one completed (made, and handed over).</summary>
    public static bool IsToMake(SalesOrderStatus status) => status is SalesOrderStatus.Confirmed or SalesOrderStatus.Completed;

    private static ProductionDay DayOf(DateOnly day, IEnumerable<SalesOrder> orders, IEnumerable<ProductionCount> counts)
    {
        var countOf = counts.ToDictionary(c => (c.ProductId, Unit: c.Unit.ToUpperInvariant()));
        var lines = orders.SelectMany(o => o.Lines.Select(l => (Order: o, Line: l))).ToList();
        var products = lines
            .GroupBy(l => (l.Line.ProductId, Unit: l.Line.Unit.ToUpperInvariant()))
            .Select(product =>
            {
                var last = product.Last().Line;
                var count = countOf.GetValueOrDefault(product.Key);
                countOf.Remove(product.Key);
                var isMadeHere = last.RmsProductId is not null;
                return new ProductionProductRow(
                    day,
                    product.Key.ProductId,
                    last.ProductCode,
                    last.ProductName,
                    last.Unit,
                    isMadeHere,
                    product.Sum(l => l.Line.Quantity),
                    isMadeHere ? count?.Produced ?? 0m : 0m,
                    isMadeHere ? count?.Version : null,
                    OrdersOf(product));
            })
            .ToList();

        // What was made for orders since cancelled still shows, all of it extra, so nothing made is lost from sight.
        products.AddRange(countOf.Values.Where(c => c.Produced != 0m).Select(c => new ProductionProductRow(
            day, c.ProductId, c.Product?.Code ?? string.Empty, c.Product?.Name ?? string.Empty, c.Unit, true, 0m, c.Produced, c.Version, [])));

        var sorted = products
            .OrderBy(p => p.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Product, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Unit, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new ProductionDay(day, [.. sorted.Where(p => p.IsMadeHere)], [.. sorted.Where(p => !p.IsMadeHere)]);
    }

    // Each order wanting the product once, its lines of it added up: by the time it's needed (any time last), then number.
    private static List<ProductionOrderRow> OrdersOf(IEnumerable<(SalesOrder Order, SalesOrderLine Line)> lines) =>
    [
        .. lines.GroupBy(l => l.Order.Id)
            .Select(order =>
            {
                var o = order.First().Order;
                return new ProductionOrderRow(
                    o.Id, o.Number ?? string.Empty, o.CustomerName, o.NeededAt, o.Fulfillment, o.Status == SalesOrderStatus.Completed, order.Sum(l => l.Line.Quantity));
            })
            .OrderBy(o => o.NeededAt is null).ThenBy(o => o.NeededAt).ThenBy(o => o.OrderNumber, StringComparer.Ordinal),
    ];
}
