using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>
/// A purchase order as the Purchase Orders screen lists it; how much of it has come, and whether everything ordered has
/// (<paramref name="AllIn"/>), which the percentage, rounded, can't say.
/// </summary>
public sealed record PurchaseOrderSummary(
    int Id, string? Number, PurchaseOrderStatus Status, DateOnly OrderedOn, int SupplierId, string Supplier, DateOnly? ExpectedOn,
    int CreatedByUserId, DateTime? UpdatedAt, decimal ReceivedPercent = 0m, bool AllIn = false);

/// <summary>
/// A purchase order's line: its id (0 for a new one), the item, a unit of its own, how many and at what price; its discount
/// (a percentage, or an amount off each unit) (docs/adr/0027).
/// </summary>
public sealed record PurchaseOrderLineDetail(
    int Id, int ItemId, int UnitId, decimal Quantity, decimal UnitPrice,
    decimal UomFactor = 0m, decimal StandardQuantity = 0m, decimal ReceivedStandardQuantity = 0m,
    decimal Discount = 0m, bool IsDiscountPercent = false, decimal ReturnedStandardQuantity = 0m);

/// <summary>
/// A purchase order as its form edits it: where it's received into, the supplier's reference, and its taxing scheme
/// (docs/adr/0042), with the tax's name and rate it keeps (the server's to set: the scheme's while its lines can change), and how its prices stand to VAT
/// (docs/adr/0051; none sent is as it was saved, on top to start with).
/// </summary>
public sealed record PurchaseOrderDetail(
    int Id, string? Number, PurchaseOrderStatus Status, DateOnly OrderedOn, int SupplierId, DateOnly? ExpectedOn, string? Remarks, string? Reason,
    int CreatedByUserId, string? CreatedBy, DateTime? UpdatedAt, IReadOnlyList<PurchaseOrderLineDetail> Lines,
    int? LocationId = null, string? SupplierReference = null, decimal TaxRate = 0m, int? TaxingSchemeId = null, string TaxName = "",
    VatType? VatType = null);

/// <summary>A purchase order's Save or Submit: a new one has Id 0; <paramref name="OpenedSavedAt"/> is SavedVersionRules'; <paramref name="SaveKey"/> is a new one's own, the same each time it's sent (docs/adr/0054).</summary>
public sealed record PurchaseOrderSaveRequest(PurchaseOrderDetail Order, DateTime? OpenedSavedAt, Guid? SaveKey = null);

/// <summary>A step taken on a saved order (Approve, Decline, Place, Complete, Reopen, Cancel), with why where it needs one.</summary>
public sealed record PurchaseOrderStep(int Id, DateTime? OpenedSavedAt, string? Reason = null);

/// <summary>A supplier's last price for an item, any VAT in it (docs/adr/0053), of a unit of <paramref name="UnitFactor"/> standard units, as a new line starts from.</summary>
public sealed record CatalogPrice(int SupplierId, int ItemId, decimal? LastPrice, decimal UnitFactor);

/// <summary>
/// The price last ordered at for an item, from any supplier, per one standard unit, not rounded, before discount, and how it
/// stood to VAT, at what rate.
/// </summary>
public sealed record LastOrderedPrice(int ItemId, decimal StandardUnitPrice, VatType VatType = VatType.NoVat, decimal TaxRate = 0m);

/// <summary>
/// What an order's item list tells of an item besides its name: the category it's filed in, what's on hand and still to come
/// on open orders, and the point it's reordered at, in standard units.
/// </summary>
public sealed record ItemFigures(int ItemId, string? Category, decimal OnHand, decimal OnOrder, decimal? ReorderPoint);

/// <summary>
/// The taxing scheme a supplier's orders start with, none without one (docs/adr/0042), and how their prices stand to VAT on
/// an order that has any (docs/adr/0051).
/// </summary>
public sealed record SupplierTaxingScheme(int SupplierId, int? TaxingSchemeId, VatType VatType = VatType.Exclusive);

/// <summary>
/// What a purchase order's form picks from: the items, units, suppliers and locations; the catalogs and the prices last
/// ordered at; the taxing schemes, with the one each supplier's orders start with (docs/adr/0042); and which fields the
/// Receive tab asks for (Settings → Stock and Purchasing); and what the item list tells of each item.
/// </summary>
public sealed record PurchasingChoices(
    IReadOnlyList<ReceivingItemChoice> Items, IReadOnlyList<UnitOfMeasureDetail> Units, IReadOnlyList<Choice> Suppliers, IReadOnlyList<CatalogPrice> Prices,
    IReadOnlyList<LocationDetail> Locations, IReadOnlyList<LastOrderedPrice> LastPrices, IReadOnlyList<TaxingSchemeDetail> TaxingSchemes,
    IReadOnlyList<SupplierTaxingScheme> SupplierSchemes, ReceivingFields Receiving, bool AllowsNegativeStock,
    IReadOnlyList<ItemFigures>? Figures = null)
{
    /// <summary>Nothing picked from yet, as the view stands before its first load.</summary>
    public static PurchasingChoices Empty { get; } = new([], [], [], [], [], [], [], [], ReceivingFields.Default, false);

    /// <summary>The Receive tab asks for a sublocation: without it, what came goes to its item's own at its item's location.</summary>
    public bool ReceivesSublocation => Receiving.Sublocation;

    /// <summary>The scheme <paramref name="supplierId"/>'s orders start with, while it's in use; none without one.</summary>
    public TaxingSchemeDetail? SchemeOfSupplier(int supplierId) =>
        SupplierSchemes.FirstOrDefault(s => s.SupplierId == supplierId) is { } theirs
            ? TaxingSchemes.FirstOrDefault(t => t.Id == theirs.TaxingSchemeId && t.IsActive)
            : null;
}

/// <summary>
/// An item due for reordering (Reorder Stock): what's on hand and on order, its reorder figures, and the suggestion, in its
/// purchasing unit, from its preferred supplier (or its last) at their last price, any VAT in it (docs/adr/0053).
/// </summary>
public sealed record ReorderLine(
    int ItemId, string Name, decimal OnHand, decimal OnOrder, decimal ReorderPoint, string StandardUnit,
    int UnitId, string Unit, decimal UnitFactor, decimal Suggested, int? SupplierId, string? Supplier, decimal? UnitPrice);

/// <summary>Make Purchase Orders: the lines picked, each with its supplier; one draft per supplier.</summary>
public sealed record MakeOrdersRequest(IReadOnlyList<MakeOrderLine> Lines, Guid? SaveKey = null);

/// <summary>A line Make Purchase Orders puts on its supplier's order, its price as it was shown: any VAT in it (docs/adr/0053), however the order has its own.</summary>
public sealed record MakeOrderLine(int ItemId, int SupplierId, int UnitId, decimal Quantity, decimal UnitPrice);
