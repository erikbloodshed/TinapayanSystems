using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// An item's lot (docs/adr/0023): its number, its expiry (required when the item tracks expiry), the day it was received
/// and who from. An item, lot number and expiry are unique together. The receipt lines that brought it in name it
/// (ReceiptLine.LotId); it names none back, so the two tables don't refer to each other in a circle.
/// </summary>
public sealed class StockLot
{
    public const int LotNumberMaxLength = 50;

    public int Id { get; set; }

    public int ItemId { get; set; }

    public string LotNumber { get; set; } = string.Empty;

    public DateOnly? ExpiryDate { get; set; }

    public DateOnly ReceivedOn { get; set; }

    public int? SupplierId { get; set; }
}

/// <summary>
/// How much of an item's lot is at a location and sublocation ('' for none), in standard units, never below 0
/// (docs/adr/0022). Written by StockPoster alone.
/// </summary>
public sealed class StockLevel
{
    public long Id { get; set; }

    public int ItemId { get; set; }

    public int LotId { get; set; }

    public int LocationId { get; set; }

    public string Sublocation { get; set; } = string.Empty;

    public decimal Quantity { get; set; }
}

/// <summary>
/// One line of the append-only stock log (docs/adr/0022): what moved, how much (above 0, standard units), from where
/// (none: from outside) and to where (none: it left), by which form and whom. Written by StockPoster alone; never changed.
/// </summary>
public sealed class StockMovement
{
    public const int FormTypeMaxLength = 4;
    public const int FormNumberMaxLength = 20;
    public const int RemarksMaxLength = 300;

    public long Id { get; set; }

    public DateTime OccurredAt { get; set; }

    public StockMovementType Type { get; set; }

    public int ItemId { get; set; }

    public int LotId { get; set; }

    public decimal Quantity { get; set; }

    public int? FromLocationId { get; set; }

    public string? FromSublocation { get; set; }

    public int? ToLocationId { get; set; }

    public string? ToSublocation { get; set; }

    /// <summary>The department, on a release or a return to stores (docs/adr/0026).</summary>
    public int? DepartmentId { get; set; }

    /// <summary>The form's series: RR, MIS, RTS…</summary>
    public string FormType { get; set; } = string.Empty;

    public int FormId { get; set; }

    public string FormNumber { get; set; } = string.Empty;

    public int UserId { get; set; }

    public string? Remarks { get; set; }
}

/// <summary>
/// A receiving report, RR, made on a purchase order's Receive tab (docs/adr/0027): what came in from a supplier, line by
/// line, each with its lot, expiry, place and whether it was accepted. A draft takes no number and can change; posting
/// numbers it and brings its accepted lines into stock, and it never changes after (docs/adr/0024). One from before has
/// no order: Receiving took those until 2026-12-15.
/// </summary>
public sealed class Receipt
{
    public const int ReferenceMaxLength = 50;
    public const int RemarksMaxLength = 500;

    public int Id { get; set; }

    /// <summary>RR-YYYY-####, given as it's posted; null for a draft.</summary>
    public string? Number { get; set; }

    public ReceiptStatus Status { get; set; }

    public DateOnly ReceivedOn { get; set; }

    public int SupplierId { get; set; }

    /// <summary>The purchase order it was received against; none for a delivery with none.</summary>
    public int? PurchaseOrderId { get; set; }

    /// <summary>The supplier's delivery receipt or invoice number.</summary>
    public string? Reference { get; set; }

    public string? Remarks { get; set; }

    public int CreatedByUserId { get; set; }

    public int? PostedByUserId { get; set; }

    public DateTime? PostedAt { get; set; }

    /// <summary>Who voided it by reopening its purchase order, and when; none while it stands.</summary>
    public int? VoidedByUserId { get; set; }

    public DateTime? VoidedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public List<ReceiptLine> Lines { get; set; } = [];
}

/// <summary>
/// A receipt's line: the item, the unit it was counted in with how many standard units one was then (UomFactor) and the
/// quantity typed, its standard quantity, the lot, the place, the temperature taken, and whether it was accepted.
/// </summary>
public sealed class ReceiptLine
{
    public const int RejectReasonMaxLength = 200;

    public int Id { get; set; }

    public int ReceiptId { get; set; }

    public int SortOrder { get; set; }

    public int ItemId { get; set; }

    /// <summary>The purchase order's line it brings in, on a receipt against one.</summary>
    public int? PurchaseOrderLineId { get; set; }

    public int UnitId { get; set; }

    public decimal UomFactor { get; set; }

    public decimal Quantity { get; set; }

    public decimal StandardQuantity { get; set; }

    /// <summary>The supplier's lot number; one left empty is the receipt's number and the line's, as it's posted.</summary>
    public string LotNumber { get; set; } = string.Empty;

    public DateOnly? ExpiryDate { get; set; }

    public int LocationId { get; set; }

    public string Sublocation { get; set; } = string.Empty;

    /// <summary>The temperature taken on arrival, °C, for chilled and frozen goods.</summary>
    public decimal? Temperature { get; set; }

    public bool IsRejected { get; set; }

    public string? RejectReason { get; set; }

    /// <summary>The lot it made, as it was posted.</summary>
    public int? LotId { get; set; }

    /// <summary>
    /// What one of its unit cost: its purchase order line's price after discount, without VAT (docs/adr/0027); none on a
    /// delivery with no order.
    /// </summary>
    public decimal? UnitPrice { get; set; }

    /// <summary>
    /// The day it came, as its row on the order's Receive tab says (inFlow's Receive Date, docs/adr/0027): its RR's date
    /// once it's posted; none on a line from before rows had their own day, which takes its receipt's.
    /// </summary>
    public DateOnly? ReceivedOn { get; set; }
}
