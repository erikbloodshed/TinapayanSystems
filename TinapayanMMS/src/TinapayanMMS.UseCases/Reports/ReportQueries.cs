using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.UseCases.Reports;

/// <summary>An item to pick for the Stock Card.</summary>
public sealed record ReportItemChoice(int Id, string Name, string Unit, bool IsActive);

/// <summary>An item at a place on a day, in its standard unit, and as it's counted when that's in another ("3 sack + 7.5 kg").</summary>
public sealed record StockOnHandRow(
    int ItemId, string Item, string Category, string Place, decimal Quantity, string Unit, string InCountingUnit);

/// <summary>A movement on the Stock Card, with the balance after it.</summary>
public sealed record StockCardRow(
    DateTime OccurredAt, StockMovementType Type, string FormNumber, decimal In, decimal Out, decimal Balance, string? From,
    string? To, string? Department, string What);

/// <summary>An item's Stock Card between two days: the balance before the first, the movements, the balance after the last.</summary>
public sealed record StockCardReport(decimal Opening, IReadOnlyList<StockCardRow> Lines, decimal Closing, string Unit);

/// <summary>What a department took of an item between two days.</summary>
public sealed record ConsumptionRow(string Department, int ItemId, string Item, decimal Released, decimal Returned, decimal Consumed, string Unit);

/// <summary>An item at or below its reorder point, with what's on order for it.</summary>
public sealed record LowStockRow(
    int ItemId, string Item, string Category, decimal OnHand, decimal OnOrder, decimal ReorderPoint, decimal? ReorderQuantity, string Unit,
    string Supplier);

/// <summary>
/// A purchase order's line: what was ordered, what's come in, what of it went back to the supplier, and what's still to
/// come, in the standard unit.
/// </summary>
public sealed record OrderStatusRow(
    int PurchaseOrderId, string Number, string Supplier, DateOnly OrderedOn, DateOnly? ExpectedOn, PurchaseOrderStatus Status, int ItemId,
    string Item, decimal Ordered, decimal Received, decimal Returned, decimal Remaining, string Unit, string Step);

/// <summary>The Reports screen's tables, each worked out from the movement log (ReportRules), with Reports' View right.</summary>
public interface IReportQueries
{
    Task<IReadOnlyList<ReportItemChoice>> ItemsAsync(CancellationToken cancellationToken);

    /// <summary>Every item at every place as the end of <paramref name="asOf"/> left it.</summary>
    Task<IReadOnlyList<StockOnHandRow>> StockOnHandAsync(DateOnly asOf, CancellationToken cancellationToken);

    Task<StockCardReport> StockCardAsync(int itemId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Transferred less returned to storage per department and item, between the two days, both included.</summary>
    Task<IReadOnlyList<ConsumptionRow>> ConsumptionAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<IReadOnlyList<LowStockRow>> LowStockAsync(CancellationToken cancellationToken);

    /// <summary>The lines of every open order, whenever it was ordered, and of the rest ordered between the two days, both included.</summary>
    Task<IReadOnlyList<OrderStatusRow>> PurchaseOrderStatusAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IReportQueries"/>
internal sealed class ReportQueries(
    IReportReads reads, IStockReads stock, IPurchaseOrderRepository orders, ICurrentUser current) : IReportQueries
{
    public async Task<IReadOnlyList<ReportItemChoice>> ItemsAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        return [.. (await reads.ItemsAsync(cancellationToken)).Select(i => new ReportItemChoice(i.Id, i.Name, i.Unit, i.IsActive))];
    }

    public async Task<IReadOnlyList<StockOnHandRow>> StockOnHandAsync(DateOnly asOf, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        var items = await ItemsByIdAsync(cancellationToken);
        var movements = await reads.MovementsAsync(EndOf(asOf), null, cancellationToken);
        return [.. ReportRules.OnHand(movements).Select(b =>
        {
            var item = items[b.ItemId];
            return new StockOnHandRow(
                item.Id, item.Name, item.Category, b.Place, b.Quantity, item.Unit,
                ReportRules.InCountingUnit(b.Quantity, item.CountingUnit, item.CountingFactor, item.Unit));
        }).OrderBy(r => r.Item, StringComparer.OrdinalIgnoreCase)];
    }

    public async Task<StockCardReport> StockCardAsync(int itemId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        EnsureInOrder(from, to);
        var item = (await ItemsByIdAsync(cancellationToken)).GetValueOrDefault(itemId) ?? throw new BusinessRuleException("That item no longer exists.");
        var (opening, lines) = ReportRules.Card(await reads.MovementsAsync(EndOf(to), itemId, cancellationToken), StartOf(from));
        return new(
            opening,
            [.. lines.Select(l => new StockCardRow(
                l.Movement.OccurredAt, l.Movement.Type, l.Movement.FormNumber, l.In, l.Out, l.Balance, l.Movement.From, l.Movement.To,
                l.Movement.Department, ReportRules.Words(l.Movement.Type)))],
            lines.Count == 0 ? opening : lines[^1].Balance,
            item.Unit);
    }

    public async Task<IReadOnlyList<ConsumptionRow>> ConsumptionAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        var items = await ItemsByIdAsync(cancellationToken);
        var movements = await reads.DepartmentMovementsAsync(StartOf(from), EndOf(to), cancellationToken);
        return [.. ReportRules.Consumption(movements).Select(u =>
        {
            var item = items[u.ItemId];
            return new ConsumptionRow(u.Department, item.Id, item.Name, u.Released, u.Returned, u.Consumed, item.Unit);
        })];
    }

    public async Task<IReadOnlyList<LowStockRow>> LowStockAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        // As kept, not added up from every movement: Home reads this on every PC, each time stock moves.
        var onHand = await stock.OnHandAsync(cancellationToken);
        var onOrder = await orders.OnOrderAsync(cancellationToken);
        return [.. (await reads.ItemsAsync(cancellationToken))
            .Where(i => i.IsActive && i.IsStocked && ReportRules.IsLow(onHand.GetValueOrDefault(i.Id), i.ReorderPoint))
            .Select(i => new LowStockRow(
                i.Id, i.Name, i.Category, onHand.GetValueOrDefault(i.Id), onOrder.GetValueOrDefault(i.Id), i.ReorderPoint!.Value, i.ReorderQuantity, i.Unit,
                i.Supplier))];
    }

    public async Task<IReadOnlyList<OrderStatusRow>> PurchaseOrderStatusAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        EnsureInOrder(from, to);
        var items = await ItemsByIdAsync(cancellationToken);
        var lines = await reads.OrderLinesAsync(from, to, cancellationToken);
        var allIn = lines.GroupBy(l => l.PurchaseOrderId)
            .Where(o => o.All(l => PurchaseOrderRules.Remaining(l.StandardQuantity, l.ReceivedStandardQuantity) == 0m))
            .Select(o => o.Key)
            .ToHashSet();
        return [.. lines.Select(l =>
        {
            var item = items[l.ItemId];
            return new OrderStatusRow(
                l.PurchaseOrderId, l.Number, l.Supplier, l.OrderedOn, l.ExpectedOn, l.Status, item.Id, item.Name, l.StandardQuantity,
                l.ReceivedStandardQuantity, l.ReturnedStandardQuantity, ReportRules.StillToCome(l.Status, l.StandardQuantity, l.ReceivedStandardQuantity), item.Unit,
                ReportRules.Words(l.Status, allIn.Contains(l.PurchaseOrderId)));
        })];
    }

    private async Task<Dictionary<int, ReportItem>> ItemsByIdAsync(CancellationToken cancellationToken) =>
        (await reads.ItemsAsync(cancellationToken)).ToDictionary(i => i.Id);

    private static void EnsureInOrder(DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            throw new BusinessRuleException("The last day comes before the first: select the days again.");
        }
    }

    private static DateTime StartOf(DateOnly day) => day.ToDateTime(TimeOnly.MinValue);

    private static DateTime EndOf(DateOnly day) => day.AddDays(1).ToDateTime(TimeOnly.MinValue);
}
