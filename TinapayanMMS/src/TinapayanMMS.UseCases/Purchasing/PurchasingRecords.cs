using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>A purchase order as the Purchase Orders screen lists it.</summary>
public sealed record PurchaseOrderSummary(
    int Id, string? Number, PurchaseOrderStatus Status, DateOnly OrderedOn, int SupplierId, string Supplier, DateOnly? ExpectedOn, decimal Total,
    int CreatedByUserId, DateTime? UpdatedAt);

/// <summary>A purchase order's line: its id (0 for a new one), the item, a unit of its own, how many and at what price.</summary>
public sealed record PurchaseOrderLineDetail(
    int Id, int ItemId, int UnitId, decimal Quantity, decimal UnitPrice,
    decimal? ApprovedUnitPrice = null, decimal UomFactor = 0m, decimal StandardQuantity = 0m, decimal ReceivedStandardQuantity = 0m);

/// <summary>A purchase order as its form edits it.</summary>
public sealed record PurchaseOrderDetail(
    int Id, string? Number, PurchaseOrderStatus Status, DateOnly OrderedOn, int SupplierId, DateOnly? ExpectedOn, string? Remarks, string? Reason,
    int CreatedByUserId, string? CreatedBy, string? ApprovedBy, DateTime? ApprovedAt, DateTime? UpdatedAt, IReadOnlyList<PurchaseOrderLineDetail> Lines);

/// <summary>A purchase order's Save or Submit: a new one has Id 0; <paramref name="OpenedSavedAt"/> is SavedVersionRules'.</summary>
public sealed record PurchaseOrderSaveRequest(PurchaseOrderDetail Order, DateTime? OpenedSavedAt);

/// <summary>A step taken on a saved order (Approve, Decline, Place, Close Short, Cancel), with why where it needs one.</summary>
public sealed record PurchaseOrderStep(int Id, DateTime? OpenedSavedAt, string? Reason = null);

/// <summary>A supplier's last price for an item, per their pack, as a new line's price starts from.</summary>
public sealed record CatalogPrice(int SupplierId, int ItemId, decimal LastPrice, decimal PackFactor);

/// <summary>What a purchase order's form picks from.</summary>
public sealed record PurchasingChoices(
    IReadOnlyList<ReceivingItemChoice> Items, IReadOnlyList<UnitOfMeasureDetail> Units, IReadOnlyList<Choice> Suppliers, IReadOnlyList<CatalogPrice> Prices);

/// <summary>
/// An item due for reordering (Reorder Stock): what's on hand and on order, its reorder figures, and the suggestion, in its
/// purchasing unit, from its preferred supplier (or its last) at their last price.
/// </summary>
public sealed record ReorderLine(
    int ItemId, string Code, string Name, decimal OnHand, decimal OnOrder, decimal ReorderPoint, string StandardUnit,
    int UnitId, string Unit, decimal UnitFactor, decimal Suggested, int? SupplierId, string? Supplier, decimal? UnitPrice);

/// <summary>Make Purchase Orders: the lines picked, each with its supplier; one draft per supplier.</summary>
public sealed record MakeOrdersRequest(IReadOnlyList<MakeOrderLine> Lines);

/// <summary>A line Make Purchase Orders puts on its supplier's draft.</summary>
public sealed record MakeOrderLine(int ItemId, int SupplierId, int UnitId, decimal Quantity, decimal UnitPrice);

/// <summary>What waits for the signed-in user's approval, as the title bar's badge counts it.</summary>
public sealed record ApprovalsWaiting(int PurchaseOrders, int Requisitions = 0, int Wastage = 0, int Adjustments = 0)
{
    public int Total => PurchaseOrders + Requisitions + Wastage + Adjustments;
}
