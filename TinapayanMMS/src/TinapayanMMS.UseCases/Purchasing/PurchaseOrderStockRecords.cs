using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>
/// A line a posted receipt against the order brought in, as the order's Receive tab lists it: the receipt, the order's
/// line, what came in its unit, the lot, its expiry and place, and whether it was rejected.
/// </summary>
public sealed record ReceivedOrderLine(
    int ReceiptId, int ReceiptLineId, string Number, DateOnly ReceivedOn, int PurchaseOrderLineId, int ItemId, int UnitId, decimal Quantity, decimal StandardQuantity,
    string LotNumber, DateOnly? ExpiryDate, int LocationId, string Sublocation, bool IsRejected, string? RejectReason);

/// <summary>
/// What's come against a purchase order (docs/adr/0027): its Receive tab's draft, none until one is saved, and the lines
/// its posted receipts brought in.
/// </summary>
public sealed record PurchaseOrderStock(ReceiptDetail? ReceiveDraft, IReadOnlyList<ReceivedOrderLine> Received);

/// <summary>
/// A Receive tab's Save or Receive: the order, and its draft as typed (its date, the supplier's reference, a line for each
/// order line coming in). <paramref name="OpenedSavedAt"/> is the order's, as SavedVersionRules has it: saving the tab
/// moves the order's saved version on.
/// </summary>
public sealed record PurchaseOrderReceiveRequest(int OrderId, ReceiptDetail Receipt, DateTime? OpenedSavedAt);
