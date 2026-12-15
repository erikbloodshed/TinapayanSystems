namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>What Find lists: a record of its own screen, or a numbered form.</summary>
public enum FindKind
{
    Item,
    Supplier,
    PurchaseOrder,
    /// <summary>A receiving report (RR), opened with the purchase order it was made on: its id is the order's (docs/adr/0027).</summary>
    Receipt,

    /// <summary>A return to the supplier (RTV), opened with its purchase order: its id is the order's.</summary>
    SupplierReturn,
    Requisition,

    /// <summary>A release (MIS), opened with its requisition: its id is the requisition's.</summary>
    Release,
    StoresReturn,
    Wastage,
    Adjustment,
    CountSheet,
    Transfer,
}

/// <summary>A record Find can open: what it is, its id, what it's found by (a name, or a form's number), and what goes beside it.</summary>
public sealed record FindableRow(FindKind Kind, int Id, string Name, string? Group);

/// <summary>Every item and supplier, and every form that has a number, for Find.</summary>
public interface IFindReads
{
    Task<IReadOnlyList<FindableRow>> ReadAsync(CancellationToken cancellationToken);
}
