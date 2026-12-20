using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A return, RTN (docs/adr/0050): goods going back to a supplier, out of stock, from what came in on its purchase orders; or
/// materials coming back to storage from a department, into stock, from what its material transfers took. Numbered as it's
/// first saved. Save keeps it as a draft; Return settles its lines with stock and locks it, until Reopen.
/// </summary>
public sealed class StockReturn
{
    public const int ReferenceMaxLength = 50;
    public const int RemarksMaxLength = 500;

    public int Id { get; set; }

    /// <summary>RTN-YYYY-####, given as it's first saved.</summary>
    public string Number { get; set; } = string.Empty;

    public ReturnDirection Direction { get; set; }

    public ReturnStatus Status { get; set; }

    public DateOnly ReturnedOn { get; set; }

    /// <summary>Who the goods go back to: a return to a supplier's alone.</summary>
    public int? SupplierId { get; set; }

    /// <summary>Who the materials come back from: a return to storage's alone.</summary>
    public int? DepartmentId { get; set; }

    /// <summary>The supplier's return slip, or the department's, as it's written there.</summary>
    public string? Reference { get; set; }

    public string? Remarks { get; set; }

    public int CreatedByUserId { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public List<StockReturnLine> Lines { get; set; } = [];
}

/// <summary>
/// A return's line: how much of a received line goes back to the supplier, or of an issued line comes back to storage, in
/// the item's standard unit, from or to which place, on which day, and why (docs/adr/0050).
/// </summary>
public sealed class StockReturnLine : ISettledLine
{
    public const int ReasonMaxLength = 300;

    public int Id { get; set; }

    public int StockReturnId { get; set; }

    public int SortOrder { get; set; }

    /// <summary>The purchase order's received line whose goods go back: a return to a supplier's.</summary>
    public int? ReceivedLineId { get; set; }

    /// <summary>The material transfer's line whose materials come back: a return to storage's.</summary>
    public int? IssuedLineId { get; set; }

    public int ItemId { get; set; }

    /// <summary>How much, in the item's standard unit.</summary>
    public decimal StandardQuantity { get; set; }

    /// <summary>The place it leaves from (to a supplier) or comes back to (to storage).</summary>
    public int LocationId { get; set; }

    public string Sublocation { get; set; } = string.Empty;

    public bool BringsStock { get; set; } = true;

    public DateOnly ReturnedOn { get; set; }

    public string? Reason { get; set; }

    public bool Removed { get; set; }

    public int? SettledItemId { get; set; }

    public decimal SettledStandardQuantity { get; set; }

    public int? SettledLocationId { get; set; }

    public string SettledSublocation { get; set; } = string.Empty;

    public bool SettledBringsStock { get; set; }
}
