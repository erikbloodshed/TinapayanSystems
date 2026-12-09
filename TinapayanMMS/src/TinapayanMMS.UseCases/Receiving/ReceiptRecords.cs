using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.UseCases.Receiving;

/// <summary>A receiving report as the Receiving screen lists it.</summary>
public sealed record ReceiptSummary(int Id, string? Number, ReceiptStatus Status, DateOnly ReceivedOn, int SupplierId, string Supplier, string? Reference, DateTime? UpdatedAt);

/// <summary>
/// A receipt's line as it's typed: the item, a unit of its own and the quantity, the lot and its expiry, the place, the
/// temperature, and whether it was accepted. Its factor and standard quantity are the server's to work out, as it's saved.
/// </summary>
public sealed record ReceiptLineDetail(
    int ItemId, int UnitId, decimal Quantity, string LotNumber, DateOnly? ExpiryDate, int LocationId, string Sublocation,
    decimal? Temperature, bool IsRejected, string? RejectReason, decimal UomFactor = 0m, decimal StandardQuantity = 0m, int? PurchaseOrderLineId = null);

/// <summary>A receiving report as its form edits it; a draft has no number.</summary>
public sealed record ReceiptDetail(
    int Id, string? Number, ReceiptStatus Status, DateOnly ReceivedOn, int SupplierId, string? Reference, string? Remarks,
    string? PostedBy, DateTime? PostedAt, DateTime? UpdatedAt, IReadOnlyList<ReceiptLineDetail> Lines, int? PurchaseOrderId = null, string? PurchaseOrderNumber = null);

/// <summary>A receipt's Save or Post: a new one has Id 0; <paramref name="OpenedSavedAt"/> is SavedVersionRules'.</summary>
public sealed record ReceiptSaveRequest(ReceiptDetail Receipt, DateTime? OpenedSavedAt);

/// <summary>An item as a receipt's line picks it: its units with their factors, whether it expires, where it goes.</summary>
public sealed record ReceivingItemChoice(
    int Id, string Code, string Name, bool IsActive, bool TracksExpiry, int? ShelfLifeDays, int? DefaultLocationId, string DefaultSublocation,
    int StandardUnitId, int? PurchasingUnitId, decimal? PurchasingFactor, int? IssuingUnitId, decimal? IssuingFactor);

/// <summary>A placed purchase order's line as a receipt against it starts from: what's still to come, in the line's unit.</summary>
public sealed record OpenOrderLine(int LineId, int ItemId, int UnitId, decimal UomFactor, decimal Remaining);

/// <summary>A placed purchase order goods can still come against.</summary>
public sealed record OpenPurchaseOrder(int Id, string Number, int SupplierId, IReadOnlyList<OpenOrderLine> Lines);

/// <summary>What a receipt's form picks from, the placed purchase orders included.</summary>
public sealed record ReceivingChoices(
    IReadOnlyList<ReceivingItemChoice> Items, IReadOnlyList<UnitOfMeasureDetail> Units, IReadOnlyList<LocationDetail> Locations, IReadOnlyList<Choice> Suppliers,
    IReadOnlyList<OpenPurchaseOrder> OpenOrders);
