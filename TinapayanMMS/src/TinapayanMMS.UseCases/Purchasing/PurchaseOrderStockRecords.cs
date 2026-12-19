namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>
/// A line of what came in on the order, as its Receive tab holds it (docs/adr/0045): the order's line it brings in, what
/// came in one of the item's units, the lot and its expiry, where it was put away, the temperature taken, the day it came
/// and the supplier's DR it came on. Its factor, standard quantity, lot and price (its order line's after discount) are the
/// server's to work out as it's saved. A line with no id is new; one with no lot brought no stock in, its item non-stocked
/// (docs/adr/0047).
/// </summary>
public sealed record ReceivedLineDetail(
    int Id, int PurchaseOrderLineId, int ItemId, int UnitId, decimal Quantity, string? LotNumber, DateOnly? ExpiryDate, int LocationId, string? Sublocation,
    decimal? Temperature, DateOnly ReceivedOn, string? Reference, decimal UomFactor = 0m, decimal StandardQuantity = 0m, decimal? UnitPrice = null, int? LotId = null);

/// <summary>
/// A line of what went back to the supplier, as the order's Return tab holds it (docs/adr/0045): the received line whose
/// goods go back, the place they go from, how much, in standard units, the day they went and why. Its item and lot are the
/// server's to take from the received line.
/// </summary>
public sealed record ReturnedLineDetail(
    int Id, int ReceivedLineId, int LocationId, string? Sublocation, decimal Quantity, DateOnly ReturnedOn, string? Reason, int ItemId = 0, int LotId = 0);

/// <summary>
/// Goods of the order that can go back, as a Return line picks them: a received line's lot at a place it's at, what's on
/// hand of it there, and what came in on the line, in standard units; <see cref="At"/> is its row on the Receive tab.
/// </summary>
public sealed record ReturnableLot(
    int ReceivedLineId, int At, int PurchaseOrderLineId, int ItemId, int LotId, string LotNumber, DateOnly? ExpiryDate,
    int LocationId, string Sublocation, decimal OnHand, decimal Came);

/// <summary>
/// What's come against a purchase order and gone back (docs/adr/0045): the lines of its Receive tab and its Return tab as
/// they were last saved, and the lots that can go back.
/// </summary>
public sealed record PurchaseOrderStock(
    IReadOnlyList<ReceivedLineDetail> Received, IReadOnlyList<ReturnedLineDetail> Returned, IReadOnlyList<ReturnableLot> Returnable);

/// <summary>
/// The Receive and Return tabs' Save (docs/adr/0045): the order, its Receive tab's lines as typed and its Return tab's,
/// either left as saved when it's null. <paramref name="OpenedSavedAt"/> is the order's, as SavedVersionRules has it: saving
/// the tabs moves the order's saved version on. With <paramref name="Completes"/>, Receive Everything also completes the
/// order once nothing of it is still to come, which takes the Purchase Orders right's Edit, as Complete Order does.
/// </summary>
public sealed record PurchaseOrderStockRequest(
    int OrderId, IReadOnlyList<ReceivedLineDetail>? Received, DateTime? OpenedSavedAt, IReadOnlyList<ReturnedLineDetail>? Returned = null,
    bool Completes = false);
