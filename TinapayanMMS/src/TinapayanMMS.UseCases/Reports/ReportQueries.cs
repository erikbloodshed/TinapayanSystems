using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.UseCases.Reports;

/// <summary>An item to pick for the Stock Card.</summary>
public sealed record ReportItemChoice(int Id, string Code, string Name, string Unit, bool IsActive);

/// <summary>A lot at a place on a day, in the item's standard unit, and in its purchasing unit when it has one ("4 sack").</summary>
public sealed record StockOnHandRow(
    int ItemId, string Code, string Item, string Category, string LotNumber, DateOnly? ExpiryDate, string Place, decimal Quantity, string Unit,
    string InPurchasingUnits);

/// <summary>A movement on the Stock Card, with the balance after it.</summary>
public sealed record StockCardRow(
    DateTime OccurredAt, StockMovementType Type, string FormNumber, string LotNumber, decimal In, decimal Out, decimal Balance, string? From,
    string? To, string? Department, string What);

/// <summary>An item's Stock Card between two days: the balance before the first, the movements, the balance after the last.</summary>
public sealed record StockCardReport(decimal Opening, IReadOnlyList<StockCardRow> Lines, decimal Closing, string Unit);

/// <summary>What a department took of an item between two days.</summary>
public sealed record ConsumptionRow(string Department, int ItemId, string Code, string Item, decimal Released, decimal Returned, decimal Consumed, string Unit);

/// <summary>An item at or below its reorder point, with what's on order for it.</summary>
public sealed record LowStockRow(
    int ItemId, string Code, string Item, string Category, decimal OnHand, decimal OnOrder, decimal ReorderPoint, decimal? ReorderQuantity, string Unit,
    string Supplier);

/// <summary>A lot past its expiry, or within the near-expiry days, at a place.</summary>
public sealed record ExpiringRow(
    int ItemId, string Code, string Item, string LotNumber, DateOnly ExpiryDate, int DaysLeft, string Place, decimal Quantity, string Unit, ExpiryState State)
{
    /// <summary>"Expired", or "Near expiry".</summary>
    public string StateText => State == ExpiryState.Expired ? "Expired" : "Near expiry";
}

/// <summary>
/// A purchase order's line: what was ordered, what's come in, what of it went back to the supplier, and what's still to
/// come, in the standard unit.
/// </summary>
public sealed record OrderStatusRow(
    int PurchaseOrderId, string Number, string Supplier, DateOnly OrderedOn, DateOnly? ExpectedOn, PurchaseOrderStatus Status, int ItemId, string Code,
    string Item, decimal Ordered, decimal Received, decimal Returned, decimal Remaining, string Unit, string Step);

/// <summary>The Reports screen's tables, each worked out from the movement log (ReportRules), with Reports' View right.</summary>
public interface IReportQueries
{
    Task<IReadOnlyList<ReportItemChoice>> ItemsAsync(CancellationToken cancellationToken);

    /// <summary>Every lot at every place as the end of <paramref name="asOf"/> left it.</summary>
    Task<IReadOnlyList<StockOnHandRow>> StockOnHandAsync(DateOnly asOf, CancellationToken cancellationToken);

    Task<StockCardReport> StockCardAsync(int itemId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>Released less returned per department and item, between the two days, both included.</summary>
    Task<IReadOnlyList<ConsumptionRow>> ConsumptionAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<IReadOnlyList<LowStockRow>> LowStockAsync(CancellationToken cancellationToken);

    /// <summary>The lots with stock that are past their expiry or near it today (Settings → Stock and Purchasing), soonest first.</summary>
    Task<IReadOnlyList<ExpiringRow>> ExpiringAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<OrderStatusRow>> PurchaseOrderStatusAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="IReportQueries"/>
internal sealed class ReportQueries(
    IReportReads reads, IPurchaseOrderRepository orders, IStoresSettingsRepository settings, ICurrentUser current, TimeProvider clock) : IReportQueries
{
    public async Task<IReadOnlyList<ReportItemChoice>> ItemsAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        return [.. (await reads.ItemsAsync(cancellationToken)).Select(i => new ReportItemChoice(i.Id, i.Code, i.Name, i.Unit, i.IsActive))];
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
                item.Id, item.Code, item.Name, item.Category, b.LotNumber, b.ExpiryDate, b.Place, b.Quantity, item.Unit,
                ReportRules.InPurchasingUnits(b.Quantity, item.PurchasingUnit, item.PurchasingFactor));
        }).OrderBy(r => r.Code, StringComparer.OrdinalIgnoreCase)];
    }

    public async Task<StockCardReport> StockCardAsync(int itemId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        if (to < from)
        {
            throw new BusinessRuleException("The last day comes before the first: pick the days again.");
        }

        var item = (await ItemsByIdAsync(cancellationToken)).GetValueOrDefault(itemId) ?? throw new BusinessRuleException("That item no longer exists.");
        var (opening, lines) = ReportRules.Card(await reads.MovementsAsync(EndOf(to), itemId, cancellationToken), StartOf(from));
        return new(
            opening,
            [.. lines.Select(l => new StockCardRow(
                l.Movement.OccurredAt, l.Movement.Type, l.Movement.FormNumber, l.Movement.LotNumber, l.In, l.Out, l.Balance, l.Movement.From, l.Movement.To,
                l.Movement.Department, ReportRules.Words(l.Movement.Type)))],
            lines.Count == 0 ? opening : lines[^1].Balance,
            item.Unit);
    }

    public async Task<IReadOnlyList<ConsumptionRow>> ConsumptionAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        var items = await ItemsByIdAsync(cancellationToken);
        var start = StartOf(from);
        var movements = (await reads.MovementsAsync(EndOf(to), null, cancellationToken)).Where(m => m.OccurredAt >= start);
        return [.. ReportRules.Consumption(movements).Select(u =>
        {
            var item = items[u.ItemId];
            return new ConsumptionRow(u.Department, item.Id, item.Code, item.Name, u.Released, u.Returned, u.Consumed, item.Unit);
        })];
    }

    public async Task<IReadOnlyList<LowStockRow>> LowStockAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        var onHand = ReportRules.OnHand(await reads.MovementsAsync(DateTime.MaxValue, null, cancellationToken))
            .GroupBy(b => b.ItemId).ToDictionary(g => g.Key, g => g.Sum(b => b.Quantity));
        var onOrder = await orders.OnOrderAsync(cancellationToken);
        return [.. (await reads.ItemsAsync(cancellationToken))
            .Where(i => i.IsActive && ReportRules.IsLow(onHand.GetValueOrDefault(i.Id), i.ReorderPoint))
            .Select(i => new LowStockRow(
                i.Id, i.Code, i.Name, i.Category, onHand.GetValueOrDefault(i.Id), onOrder.GetValueOrDefault(i.Id), i.ReorderPoint!.Value, i.ReorderQuantity, i.Unit,
                i.Supplier))];
    }

    public async Task<IReadOnlyList<ExpiringRow>> ExpiringAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        var items = await ItemsByIdAsync(cancellationToken);
        var near = (await settings.GetAsync(cancellationToken)).NearExpiryDays;
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        return [.. ReportRules.OnHand(await reads.MovementsAsync(DateTime.MaxValue, null, cancellationToken))
            .Where(b => b.ExpiryDate is not null && b.Quantity > 0m)
            .Select(b => (Balance: b, State: StockRules.StateOf(b.ExpiryDate, today, near)))
            .Where(x => x.State != ExpiryState.Fine)
            .OrderBy(x => x.Balance.ExpiryDate)
            .Select(x =>
            {
                var item = items[x.Balance.ItemId];
                var expiry = x.Balance.ExpiryDate!.Value;
                return new ExpiringRow(
                    item.Id, item.Code, item.Name, x.Balance.LotNumber, expiry, expiry.DayNumber - today.DayNumber, x.Balance.Place, x.Balance.Quantity, item.Unit,
                    x.State);
            })];
    }

    public async Task<IReadOnlyList<OrderStatusRow>> PurchaseOrderStatusAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Reports);
        var items = await ItemsByIdAsync(cancellationToken);
        var lines = await reads.OrderLinesAsync(cancellationToken);
        var allIn = lines.GroupBy(l => l.PurchaseOrderId)
            .Where(o => o.All(l => PurchaseOrderRules.Remaining(l.StandardQuantity, l.ReceivedStandardQuantity) == 0m))
            .Select(o => o.Key)
            .ToHashSet();
        return [.. lines.Select(l =>
        {
            var item = items[l.ItemId];
            return new OrderStatusRow(
                l.PurchaseOrderId, l.Number, l.Supplier, l.OrderedOn, l.ExpectedOn, l.Status, item.Id, item.Code, item.Name, l.StandardQuantity,
                l.ReceivedStandardQuantity, l.ReturnedStandardQuantity, ReportRules.StillToCome(l.Status, l.StandardQuantity, l.ReceivedStandardQuantity), item.Unit,
                ReportRules.Words(l.Status, allIn.Contains(l.PurchaseOrderId)));
        })];
    }

    private async Task<Dictionary<int, ReportItem>> ItemsByIdAsync(CancellationToken cancellationToken) =>
        (await reads.ItemsAsync(cancellationToken)).ToDictionary(i => i.Id);

    private static DateTime StartOf(DateOnly day) => day.ToDateTime(TimeOnly.MinValue);

    private static DateTime EndOf(DateOnly day) => day.AddDays(1).ToDateTime(TimeOnly.MinValue);
}
