namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>
/// A line of what came in on the order, as its Receive tab holds it (docs/adr/0045): the order's line it brings in, what
/// came in one of the item's units, where it was put away, the day it came and the supplier's DR it
/// came on. Its factor, standard quantity, price (its order line's after discount) and whether it brought stock in are the
/// server's to work out as it's saved. A line with no id is new; one that brought no stock in is a non-stocked item's
/// (docs/adr/0047).
/// </summary>
public sealed record ReceivedLineDetail(
    int Id, int PurchaseOrderLineId, int ItemId, int UnitId, decimal Quantity, int LocationId, string? Sublocation,
    DateOnly ReceivedOn, string? Reference, decimal UomFactor = 0m, decimal StandardQuantity = 0m, decimal? UnitPrice = null,
    bool BringsStock = true);

/// <summary>
/// What's come against a purchase order (docs/adr/0045): the lines of its Receive tab as they were last saved. What went back
/// to the supplier is on returns (docs/adr/0050).
/// </summary>
public sealed record PurchaseOrderStock(IReadOnlyList<ReceivedLineDetail> Received);

/// <summary>
/// The Receive tab's Save (docs/adr/0045): the order and its Receive tab's lines as typed, left as saved when it's null.
/// <paramref name="OpenedSavedAt"/> is the order's, as SavedVersionRules has it: saving the tab moves the order's saved
/// version on. With <paramref name="Completes"/>, Receive Everything also completes the order once nothing of it is still
/// to come, which takes the Purchase Orders right's Edit, as Complete Order does.
/// </summary>
public sealed record PurchaseOrderStockRequest(
    int OrderId, IReadOnlyList<ReceivedLineDetail>? Received, DateTime? OpenedSavedAt, bool Completes = false);
