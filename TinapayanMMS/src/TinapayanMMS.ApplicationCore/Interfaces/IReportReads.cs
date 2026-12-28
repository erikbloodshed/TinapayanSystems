using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>
/// An item as the reports name it: its category, its standard unit, the unit it's counted in when that's another (docs/adr/0060),
/// what it's reordered by, and whether its stock is kept (docs/adr/0047).
/// </summary>
public sealed record ReportItem(
    int Id, string Name, string Category, string Unit, string? CountingUnit, decimal? CountingFactor,
    decimal? ReorderPoint, decimal? ReorderQuantity, string Supplier, bool IsActive, bool IsStocked = true);

/// <summary>
/// A movement as the reports fold it: the places it left and reached, by name ("Warehouse/A1"), and the department it went
/// to or came back from.
/// </summary>
public sealed record ReportMovement(
    DateTime OccurredAt, StockMovementType Type, int ItemId, string? From, string? To, decimal Quantity, string FormNumber, string? Department);

/// <summary>A line of a purchase order past its draft, with its order's number, step and supplier.</summary>
public sealed record ReportOrderLine(
    int PurchaseOrderId, string Number, PurchaseOrderStatus Status, DateOnly OrderedOn, DateOnly? ExpectedOn, string Supplier,
    int ItemId, decimal StandardQuantity, decimal ReceivedStandardQuantity, decimal ReturnedStandardQuantity);

/// <summary>What the reports read: every figure in them is worked out from these (ReportRules).</summary>
public interface IReportReads
{
    /// <summary>Every item, by name.</summary>
    Task<IReadOnlyList<ReportItem>> ItemsAsync(CancellationToken cancellationToken);

    /// <summary>The movements before <paramref name="before"/>, of one item or every one, oldest first.</summary>
    Task<IReadOnlyList<ReportMovement>> MovementsAsync(DateTime before, int? itemId, CancellationToken cancellationToken);

    /// <summary>The movements to and from a department from <paramref name="from"/> and before <paramref name="before"/>, oldest first.</summary>
    Task<IReadOnlyList<ReportMovement>> DepartmentMovementsAsync(DateTime from, DateTime before, CancellationToken cancellationToken);

    /// <summary>
    /// The lines of every purchase order with a number that's open, whenever it was ordered, or was ordered from
    /// <paramref name="from"/> to <paramref name="to"/>, both included; newest order first.
    /// </summary>
    Task<IReadOnlyList<ReportOrderLine>> OrderLinesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
}
