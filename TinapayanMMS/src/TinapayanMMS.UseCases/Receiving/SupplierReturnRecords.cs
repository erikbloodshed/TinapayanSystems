using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.UseCases.Receiving;

/// <summary>
/// A return's line: a lot of an item at a place, and how much of it goes back, in standard units; on a return made on a
/// purchase order, the receipt line whose goods go back.
/// </summary>
public sealed record SupplierReturnLineDetail(
    int ItemId, int LotId, int LocationId, string Sublocation, decimal Quantity, int? ReceiptLineId = null, DateOnly? ReturnedOn = null, string? Reason = null);

/// <summary>A return to the supplier: an order's Return tab's draft, or one posted; one made on a purchase order names it.</summary>
public sealed record SupplierReturnDetail(
    int Id, string? Number, ReceiptStatus Status, DateOnly ReturnedOn, int SupplierId, string? Reason, string? PostedBy, DateTime? PostedAt, DateTime? UpdatedAt,
    IReadOnlyList<SupplierReturnLineDetail> Lines, int? PurchaseOrderId = null, string? PurchaseOrderNumber = null);
