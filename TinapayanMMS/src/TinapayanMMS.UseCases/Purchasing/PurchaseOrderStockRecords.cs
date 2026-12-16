using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>
/// A line a posted receipt against the order brought in, as the order's Receive tab lists it: the receipt, the order's
/// line, what came in its unit, the lot, its expiry and place, and whether it was rejected; the receipt's reference and
/// the line's temperature, for its slip; voided when reopening the order took it back (docs/adr/0024). A voided line
/// whose order line was taken away or given another item since names none (0), and shows its own item (docs/adr/0043).
/// </summary>
public sealed record ReceivedOrderLine(
    int ReceiptId, int ReceiptLineId, string Number, DateOnly ReceivedOn, int PurchaseOrderLineId, int ItemId, int UnitId, decimal Quantity, decimal StandardQuantity,
    string LotNumber, DateOnly? ExpiryDate, int LocationId, string Sublocation, bool IsRejected, string? RejectReason, string? Reference = null, decimal? Temperature = null, bool IsVoided = false);

/// <summary>
/// A line a posted return made on the order took back, as its Return tab lists it: the return, the receipt line whose goods
/// went back and the order line that brought them in, the lot, the place it went from, and how much, in standard units;
/// why it went back, for its slip; voided when reopening the order put it back.
/// </summary>
public sealed record ReturnedOrderLine(
    int ReturnId, int ReturnLineId, string Number, DateOnly ReturnedOn, int ReceiptLineId, int PurchaseOrderLineId, int ItemId, string LotNumber,
    int LocationId, string Sublocation, decimal Quantity, string? Reason = null, bool IsVoided = false);

/// <summary>
/// Goods of the order that can go back, as a Return line picks them: a receipt line's lot at a place it's at, what's on hand
/// of it there, and what's left to go back of the receipt line, in standard units.
/// </summary>
public sealed record ReturnableLot(
    int ReceiptLineId, string ReceiptNumber, int PurchaseOrderLineId, int ItemId, int LotId, string LotNumber, DateOnly? ExpiryDate,
    int LocationId, string Sublocation, decimal OnHand, decimal Left);

/// <summary>
/// What's come against a purchase order and gone back (docs/adr/0027): its Receive tab's draft, none until one is saved,
/// the lines its posted receipts brought in; its Return tab's draft, the lines its posted returns took back, and the lots
/// that can still go back.
/// </summary>
public sealed record PurchaseOrderStock(
    ReceiptDetail? ReceiveDraft, IReadOnlyList<ReceivedOrderLine> Received, SupplierReturnDetail? ReturnDraft, IReadOnlyList<ReturnedOrderLine> Returned,
    IReadOnlyList<ReturnableLot> Returnable);

/// <summary>
/// The Receive and Return tabs' Save, Receive or Return: the order, its Receive tab's draft as typed (its date, the
/// supplier's reference, a line for each order line coming in) and its Return tab's (the day, why, a line for each lot going
/// back), either left as saved when none. <paramref name="OpenedSavedAt"/> is the order's, as SavedVersionRules has it:
/// saving the tabs moves the order's saved version on. Receive or Return posts the lines of its tab's draft at
/// <paramref name="Posting"/>'s indexes, a row at a time, and keeps the rest as the draft; all of them when it's null. With
/// <paramref name="Completes"/>, Receive also completes the order once nothing of it is still to come, which takes the
/// Purchase Orders right's Edit, as Complete Order does.
/// </summary>
public sealed record PurchaseOrderStockRequest(
    int OrderId, ReceiptDetail? Receipt, DateTime? OpenedSavedAt, SupplierReturnDetail? Return = null, IReadOnlyList<int>? Posting = null,
    bool Completes = false);
