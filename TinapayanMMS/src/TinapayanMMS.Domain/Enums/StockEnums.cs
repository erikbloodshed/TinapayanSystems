namespace TinapayanMMS.Domain.Enums;

/// <summary>
/// Whether the warehouse keeps an item's stock (docs/adr/0047), as inFlow's product types: a stocked item's stock at each place
/// is counted; a non-stocked one is bought and released for the record alone, nothing of it kept. Stored by name.
/// </summary>
public enum InventoryType
{
    Stocked,
    NonStocked,
}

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

/// <summary>
/// A form's step (docs/adr/0024): a draft can change and takes no number; a posted one never changes. Voided is a step only
/// forms from before carry: goods from a supplier are rows on their purchase order now, settled by Save (docs/adr/0045).
/// </summary>
public enum ReceiptStatus
{
    Draft,
    Posted,
    Voided,
}

/// <summary>A material transfer's step (docs/adr/0050): a draft is typed and saved; Transferred is settled and locked, until Reopen.</summary>
public enum MaterialTransferStatus
{
    Draft,
    Transferred,
}

/// <summary>Which way a return goes (docs/adr/0050): back to the supplier, out of stock, or back to storage from a department, into it.</summary>
public enum ReturnDirection
{
    ToSupplier,
    ToStorage,
}

/// <summary>A return's step (docs/adr/0050): a draft is typed and saved; Returned is settled and locked, until Reopen.</summary>
public enum ReturnStatus
{
    Draft,
    Returned,
}

/// <summary>
/// A purchase order's step (docs/adr/0024). <see cref="Placed"/> is Open to the user: an order is, from its first save
/// (docs/adr/0041). <see cref="Received"/> and <see cref="ClosedShort"/> are one step to the user, Completed: everything
/// came, or Complete Order ended it with some still to come (docs/adr/0027). Stored by name.
/// </summary>
public enum PurchaseOrderStatus
{
    /// <summary>From before orders were open once saved (docs/adr/0041): read as <see cref="Placed"/>, and stored so at the next save.</summary>
    Draft,

    /// <inheritdoc cref="Draft"/>
    Submitted,

    /// <inheritdoc cref="Draft"/>
    Approved,

    /// <inheritdoc cref="Draft"/>
    Declined,

    /// <summary>Open: saved, and goods can come against it.</summary>
    Placed,
    PartlyReceived,

    /// <summary>Completed, everything ordered having come.</summary>
    Received,

    /// <summary>Completed by Complete Order with some still to come, and why.</summary>
    ClosedShort,
    Cancelled,
}

/// <summary>
/// A requisition's step (docs/adr/0024): a draft, then released in full (docs/adr/0041). The others are from before: one
/// submitted, approved or rejected reads as a draft; one partly released takes the rest, or is closed short.
/// </summary>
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
