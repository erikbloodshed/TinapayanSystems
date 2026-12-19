using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A purchase order, PO (the Purchase Orders screen, docs/adr/0024): open from its first save, which numbers it, with no
/// approval (docs/adr/0041); then received, in parts, and completed, by itself once everything has come or by Complete
/// Order, and reopened if more is to come; or cancelled. Each line has its discount (docs/adr/0027); its taxing scheme taxes
/// every line (docs/adr/0042).
/// </summary>
public sealed class PurchaseOrder
{
    public const int ReasonMaxLength = 300;
    public const int RemarksMaxLength = 500;
    public const int SupplierReferenceMaxLength = 50;
    public const int TaxNameMaxLength = TaxingScheme.TaxNameMaxLength;

    public int Id { get; set; }

    /// <summary>PO-YYYY-####, given as it's first saved; null only on a draft from before orders were open once saved.</summary>
    public string? Number { get; set; }

    public PurchaseOrderStatus Status { get; set; }

    public DateOnly OrderedOn { get; set; }

    public int SupplierId { get; set; }

    /// <summary>When the delivery is expected.</summary>
    public DateOnly? ExpectedOn { get; set; }

    /// <summary>Where its goods are received into, as its Receive tab starts each line; none leaves it to each item's own place.</summary>
    public int? LocationId { get; set; }

    /// <summary>The supplier's own number for it: their quotation or order number.</summary>
    public string? SupplierReference { get; set; }

    /// <summary>Its taxing scheme (docs/adr/0042); null only on an order from before schemes that had none.</summary>
    public int? TaxingSchemeId { get; set; }

    /// <summary>The tax's name, taken from its scheme while its lines can change and kept from then on: "VAT".</summary>
    public string TaxName { get; set; } = string.Empty;

    /// <summary>The tax rate, a percentage, taken from its scheme while its lines can change and kept from then on.</summary>
    public decimal TaxRate { get; set; }

    public string? Remarks { get; set; }

    public int CreatedByUserId { get; set; }

    /// <summary>Why it was completed with some still to come, or cancelled.</summary>
    public string? Reason { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public List<PurchaseOrderLine> Lines { get; set; } = [];
}

/// <summary>
/// A purchase order's line: an item in one of its units, the quantity and price, its discount, and what came.
/// </summary>
public sealed class PurchaseOrderLine
{
    public int Id { get; set; }

    public int PurchaseOrderId { get; set; }

    public int SortOrder { get; set; }

    public int ItemId { get; set; }

    public int UnitId { get; set; }

    public decimal UomFactor { get; set; }

    public decimal Quantity { get; set; }

    public decimal StandardQuantity { get; set; }

    /// <summary>The price of one of the line's unit, before discount and without tax.</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>The discount: a percentage of the price when <see cref="IsDiscountPercent"/>, else an amount off each unit.</summary>
    public decimal Discount { get; set; }

    public bool IsDiscountPercent { get; set; }

    /// <summary>What the posted receipts brought in against it, in standard units.</summary>
    public decimal ReceivedStandardQuantity { get; set; }

    /// <summary>
    /// What went back to the supplier of what came, in standard units (docs/adr/0027): never more than came, and it doesn't
    /// make the line still to come again.
    /// </summary>
    public decimal ReturnedStandardQuantity { get; set; }
}

/// <summary>
/// A line of what came in on a purchase order (docs/adr/0045): the order's line it brings in, the quantity in one of the
/// item's units, the lot it made, where it was put away, the day it came and the supplier's DR it came on. It is what the
/// order says came: the Receive tab's Save settles stock with it, and every change of it moves stock.
/// </summary>
public sealed class ReceivedLine
{
    public const int ReferenceMaxLength = 50;

    public int Id { get; set; }

    public int PurchaseOrderId { get; set; }

    public int SortOrder { get; set; }

    /// <summary>The order's line it brings in.</summary>
    public int PurchaseOrderLineId { get; set; }

    public int ItemId { get; set; }

    public int UnitId { get; set; }

    /// <summary>How many standard units one of its unit is, as it was received.</summary>
    public decimal UomFactor { get; set; }

    public decimal Quantity { get; set; }

    public decimal StandardQuantity { get; set; }

    /// <summary>The supplier's lot number; one left empty is named after the order and the line.</summary>
    public string LotNumber { get; set; } = string.Empty;

    public DateOnly? ExpiryDate { get; set; }

    public int LocationId { get; set; }

    public string Sublocation { get; set; } = string.Empty;

    /// <summary>The temperature taken on arrival, °C, for chilled and frozen goods.</summary>
    public decimal? Temperature { get; set; }

    /// <summary>
    /// The lot its stock is in: made or found as the line is saved. Null for a line that brought no stock in, its item
    /// non-stocked as it was first saved (docs/adr/0047): its lot number and sublocation are empty, and it has no expiry.
    /// </summary>
    public int? LotId { get; set; }

    /// <summary>What one of its unit cost: its order line's price after discount, without tax (docs/adr/0027).</summary>
    public decimal? UnitPrice { get; set; }

    /// <summary>The day it came (inFlow's Receive Date).</summary>
    public DateOnly ReceivedOn { get; set; }

    /// <summary>The supplier's delivery receipt or invoice number it came on (docs/adr/0045).</summary>
    public string? Reference { get; set; }
}

/// <summary>
/// A line of what went back to the supplier from a purchase order (docs/adr/0045): the received line's lot it takes out of
/// stock, how much, from where, the day it went and why. The Return tab's Save settles stock with it.
/// </summary>
public sealed class ReturnedLine
{
    public const int ReasonMaxLength = 300;

    public int Id { get; set; }

    public int PurchaseOrderId { get; set; }

    public int SortOrder { get; set; }

    /// <summary>The received line whose goods go back.</summary>
    public int ReceivedLineId { get; set; }

    public int ItemId { get; set; }

    public int LotId { get; set; }

    public int LocationId { get; set; }

    public string Sublocation { get; set; } = string.Empty;

    /// <summary>How much goes back, in standard units.</summary>
    public decimal Quantity { get; set; }

    public DateOnly ReturnedOn { get; set; }

    public string? Reason { get; set; }
}
