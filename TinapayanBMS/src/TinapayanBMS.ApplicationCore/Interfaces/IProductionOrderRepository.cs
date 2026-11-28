using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>An order as the Orders list shows it.</summary>
/// <param name="Units">All its lines' units together.</param>
/// <param name="Products">Its products, "Ube Roll, Pandesal".</param>
/// <param name="ProductIds">Its products' ids in TinapayanRMS: what a plan made from it serves.</param>
public sealed record OrderSummary(
    int Id,
    OrderKind Kind,
    string StoreName,
    string OrderNumber,
    string? CustomerName,
    DateOnly NeededOn,
    TimeOnly? NeededAt,
    OrderStatus Status,
    decimal Units,
    string Products,
    IReadOnlyList<int> ProductIds,
    uint Version);

/// <summary>The Order Register (SOP-PRD-001): the orders forwarded by the Main Store and what became of each.</summary>
public interface IProductionOrderRepository
{
    /// <summary>Every order, by needed date then time.</summary>
    Task<IReadOnlyList<OrderSummary>> GetSummariesAsync(CancellationToken cancellationToken);

    /// <summary>An order with its lines, or null when it's no longer there.</summary>
    Task<ProductionOrder?> GetAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// What <paramref name="order"/> is checked against (OrderCheckRules): the current product list, the products' rules,
    /// the units the other accepted orders take on its date (less the order it changes, which accepting it replaces), and
    /// the cut-off.
    /// </summary>
    Task<OrderCheckData> GetCheckDataAsync(ProductionOrder order, CancellationToken cancellationToken);

    /// <summary>
    /// Adds (Id 0) or updates an order after ProductionOrderRules' checks. An update moves its status only as
    /// OrderStatusRules allows, changes its store, dates and lines only while OrderStatusRules.CanEdit, and is refused
    /// with a SavedSinceException when the order has been saved since its Version. Accepting it runs the checks again in
    /// the same transaction (OrderStatusRules.EnsureCanAccept) and marks the order it changes Replaced. Returns its id.
    /// </summary>
    Task<int> SaveAsync(ProductionOrder order, CancellationToken cancellationToken);

    /// <summary>Deletes an order still being checked; one accepted or closed stays in the register.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// The accepted orders needed on <paramref name="day"/> that no plan but <paramref name="planId"/> is made from, with
    /// their lines, by time and number: what a Production Schedule for the day combines (SOP-PRD-001, step 5).
    /// </summary>
    Task<IReadOnlyList<ProductionOrder>> GetForScheduleAsync(DateOnly day, int planId, CancellationToken cancellationToken);
}
