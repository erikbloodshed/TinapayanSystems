using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Interfaces;

/// <summary>A sales order as the Sales Orders list shows it.</summary>
public sealed record SalesOrderSummary(
    int Id,
    string? Number,
    DateOnly OrderDate,
    DateOnly NeededOn,
    TimeOnly? NeededAt,
    string CustomerName,
    SalesOrderStatus Status,
    decimal TotalAmount,
    uint Version);

/// <summary>The sales orders.</summary>
public interface ISalesOrderRepository
{
    /// <summary>Every order, as the list shows it, the newest first.</summary>
    Task<IReadOnlyList<SalesOrderSummary>> GetSummariesAsync(CancellationToken cancellationToken);

    /// <summary>An order with its lines, in order; null when there's none by that id.</summary>
    Task<SalesOrder?> GetAsync(int id, CancellationToken cancellationToken);

    /// <summary>An order by its number (SO-2026-0001), with its lines; null for none.</summary>
    Task<SalesOrder?> GetByNumberAsync(string number, CancellationToken cancellationToken);

    /// <summary>
    /// Saves an order: checked (SalesOrderRules.EnsureValid), its figures worked out and stored, and a new one numbered in
    /// the same transaction. A draft's customer, dates and lines are written; a confirmed order's aren't, and a save that
    /// changes them is refused. Refused over a save since the form opened it (its Version). Returns its id.
    /// </summary>
    Task<int> SaveAsync(SalesOrder order, CancellationToken cancellationToken);

    /// <summary>Deletes a draft; any other is refused, to be cancelled instead.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);

    /// <summary>The sales (orders confirmed or completed) made on <paramref name="from"/> to <paramref name="to"/>, with their lines, for the reports.</summary>
    Task<IReadOnlyList<SalesOrder>> GetMadeBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// The orders to make (confirmed, or completed: made and handed over) needed on <paramref name="from"/> to
    /// <paramref name="to"/>, with their lines, for the Production report.
    /// </summary>
    Task<IReadOnlyList<SalesOrder>> GetNeededBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>
    /// The orders no longer drafts, with their lines, saved after <paramref name="since"/> (every one with none), the
    /// earliest saved first, at most <paramref name="limit"/>: what TinapayanBMS copies through the Sales Order API.
    /// </summary>
    Task<IReadOnlyList<SalesOrder>> GetChangedSinceAsync(DateTime? since, int limit, CancellationToken cancellationToken);
}
