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
