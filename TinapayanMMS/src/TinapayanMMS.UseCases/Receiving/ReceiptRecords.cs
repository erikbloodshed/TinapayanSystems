using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.UseCases.Receiving;

/// <summary>
/// A receipt's line as it's typed: the item, a unit of its own and the quantity, the lot and its expiry, the place, the
/// temperature, and whether it was accepted. Its factor, standard quantity and price (an order line's after discount, on a
/// receipt against one) are the server's to work out, as it's saved.
/// </summary>
public sealed record ReceiptLineDetail(
    int ItemId, int UnitId, decimal Quantity, string LotNumber, DateOnly? ExpiryDate, int LocationId, string Sublocation,
    decimal? Temperature, bool IsRejected, string? RejectReason, decimal UomFactor = 0m, decimal StandardQuantity = 0m, int? PurchaseOrderLineId = null,
    decimal? UnitPrice = null, DateOnly? ReceivedOn = null);

/// <summary>A receiving report: an order's Receive tab's draft, or one posted; a draft has no number.</summary>
public sealed record ReceiptDetail(
    int Id, string? Number, ReceiptStatus Status, DateOnly ReceivedOn, int SupplierId, string? Reference, string? Remarks,
    string? PostedBy, DateTime? PostedAt, DateTime? UpdatedAt, IReadOnlyList<ReceiptLineDetail> Lines, int? PurchaseOrderId = null, string? PurchaseOrderNumber = null);

/// <summary>An item as a receipt's line picks it: its units with their factors, whether it expires, where it goes.</summary>
public sealed record ReceivingItemChoice(
    int Id, string Code, string Name, bool IsActive, bool TracksExpiry, int? ShelfLifeDays, int? DefaultLocationId, string DefaultSublocation,
    int StandardUnitId, int? PurchasingUnitId, decimal? PurchasingFactor, int? IssuingUnitId, decimal? IssuingFactor);
