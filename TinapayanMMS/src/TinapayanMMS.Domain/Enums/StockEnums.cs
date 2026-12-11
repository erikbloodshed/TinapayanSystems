namespace TinapayanMMS.Domain.Enums;

/// <summary>What moved stock (docs/adr/0022): each a form's, or the opening stock brought in.</summary>
public enum StockMovementType
{
    Receipt,
    SupplierReturn,
    Release,
    StoresReturn,
    Wastage,
    Adjustment,
    Count,
    Transfer,
    Opening,
}

/// <summary>A receipt's step (docs/adr/0024): a draft can change and takes no number; a posted one never changes.</summary>
public enum ReceiptStatus
{
    Draft,
    Posted,
}

/// <summary>A purchase order's step (docs/adr/0024).</summary>
public enum PurchaseOrderStatus
{
    Draft,
    Submitted,
    Approved,
    Declined,
    Placed,
    PartlyReceived,
    Received,
    ClosedShort,
    Cancelled,
}

/// <summary>A requisition's step (docs/adr/0024).</summary>
public enum RequisitionStatus
{
    Draft,
    Submitted,
    Approved,
    Rejected,
    PartlyReleased,
    Released,
    ClosedShort,
    Cancelled,
}

/// <summary>Which form a stock adjustment is: a wastage report (WR) or an adjustment (ADJ) (docs/adr/0024).</summary>
public enum AdjustmentKind
{
    Wastage,
    Adjustment,
}

/// <summary>A wastage report's or adjustment's step: approving it posts it.</summary>
public enum AdjustmentStatus
{
    Draft,
    Submitted,
    Posted,
    Declined,
}

/// <summary>Why stock was wasted.</summary>
public enum WastageReason
{
    Expired,
    Damaged,
    Spoiled,
    Spilled,
    Pests,
    Other,
}

/// <summary>A count sheet's step: open while it's set up, in progress once its snapshot is taken, then completed or cancelled.</summary>
public enum CountSheetStatus
{
    Open,
    InProgress,
    Completed,
    Cancelled,
}
