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

/// <summary>A return to the supplier, RTV: stock taken back out of its lots, with why. A draft until posted (docs/adr/0024).</summary>
public sealed class SupplierReturn
{
    public const int ReasonMaxLength = 300;

    public int Id { get; set; }

    public string? Number { get; set; }

    public ReceiptStatus Status { get; set; }

    public DateOnly ReturnedOn { get; set; }

    public int SupplierId { get; set; }

    public string? Reason { get; set; }

    /// <summary>The purchase order whose goods go back, made on its Return tab; none for stock bought without one.</summary>
    public int? PurchaseOrderId { get; set; }

    public int CreatedByUserId { get; set; }

    public int? PostedByUserId { get; set; }

    public DateTime? PostedAt { get; set; }

    /// <summary>Who voided it by reopening its purchase order, and when; none while it stands.</summary>
    public int? VoidedByUserId { get; set; }

    public DateTime? VoidedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public List<SupplierReturnLine> Lines { get; set; } = [];
}

/// <summary>A return's line: a lot of an item at a place, and how much of it goes back, in standard units.</summary>
public sealed class SupplierReturnLine
{
    public int Id { get; set; }

    public int SupplierReturnId { get; set; }

    public int SortOrder { get; set; }

    public int ItemId { get; set; }

    public int LotId { get; set; }

    public int LocationId { get; set; }

    public string Sublocation { get; set; } = string.Empty;

    public decimal Quantity { get; set; }

    /// <summary>The order's receipt line whose goods go back, on a return made on a purchase order; none otherwise.</summary>
    public int? ReceiptLineId { get; set; }

    /// <summary>
    /// The day it goes back and why, as its row on the order's Return tab says (docs/adr/0027): its RTV's once it's posted;
    /// none on a line from before rows had their own, which takes its return's.
    /// </summary>
    public DateOnly? ReturnedOn { get; set; }

    public string? Reason { get; set; }
}
