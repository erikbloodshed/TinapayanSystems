using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A line whose stock moves only when its form's button says so (docs/adr/0050): Transfer for a material transfer's lines,
/// Return for a return's. It holds what's typed, which Save keeps, and what was last settled with stock, which the button
/// brings up to what's typed by posting the difference. A line taken off after it was settled is kept, <see cref="Removed"/>,
/// until the button reverses it.
/// </summary>
public interface ISettledLine
{
    int Id { get; }

    int SortOrder { get; }

    int ItemId { get; }

    /// <summary>How much, as typed, in the item's standard unit.</summary>
    decimal StandardQuantity { get; }

    int LocationId { get; }

    string Sublocation { get; }

    /// <summary>Whether it moves stock: not for a non-stocked item (docs/adr/0047), which is moved for the record only.</summary>
    bool BringsStock { get; }

    /// <summary>Taken off since it was last settled: the button reverses what it moved, and then it's gone.</summary>
    bool Removed { get; }

    /// <summary>The item it last moved; null until it's first settled.</summary>
    int? SettledItemId { get; set; }

    /// <summary>How much it last moved, in standard units.</summary>
    decimal SettledStandardQuantity { get; set; }

    /// <summary>Where it last moved it; null until it's first settled.</summary>
    int? SettledLocationId { get; set; }

    string SettledSublocation { get; set; }

    bool SettledBringsStock { get; set; }
}

/// <summary>
/// A material transfer, MT (docs/adr/0050): what the warehouse issues to a department (production, packaging, the kitchen) on
/// its slip, the materials leaving stock as they would on a sale. Numbered as it's first saved, as a purchase order is. Save
/// keeps it as a draft; Transfer deducts its lines from stock and locks it, until Reopen.
/// </summary>
public sealed class MaterialTransfer
{
    public const int SlipNumberMaxLength = 30;
    public const int ReceivedByMaxLength = 100;
    public const int RemarksMaxLength = 500;

    public int Id { get; set; }

    /// <summary>MT-YYYY-####, given as it's first saved.</summary>
    public string Number { get; set; } = string.Empty;

    public MaterialTransferStatus Status { get; set; }

    /// <summary>The day on the department's slip.</summary>
    public DateOnly TransferredOn { get; set; }

    /// <summary>The department the materials go to (Settings → Departments).</summary>
    public int DepartmentId { get; set; }

    /// <summary>Where its lines are taken from to start with.</summary>
    public int LocationId { get; set; }

    /// <summary>The number on the department's paper slip, as it's written there.</summary>
    public string? SlipNumber { get; set; }

    /// <summary>Who took the materials from the warehouse, by name.</summary>
    public string? ReceivedBy { get; set; }

    public string? Remarks { get; set; }

    public int CreatedByUserId { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public List<IssuedLine> Lines { get; set; } = [];
}

/// <summary>A material transfer's line: an item in one of its units, from a place, on a day (docs/adr/0050).</summary>
public sealed class IssuedLine : ISettledLine
{
    public int Id { get; set; }

    public int MaterialTransferId { get; set; }

    public int SortOrder { get; set; }

    public int ItemId { get; set; }

    public int UnitId { get; set; }

    /// <summary>How many standard units one of its unit is.</summary>
    public decimal UomFactor { get; set; }

    /// <summary>How much, in its unit.</summary>
    public decimal Quantity { get; set; }

    public decimal StandardQuantity { get; set; }

    public int LocationId { get; set; }

    public string Sublocation { get; set; } = string.Empty;

    public bool BringsStock { get; set; } = true;

    /// <summary>The day it left: its transfer's date (docs/adr/0062).</summary>
    public DateOnly IssuedOn { get; set; }

    public bool Removed { get; set; }

    public int? SettledItemId { get; set; }

    public decimal SettledStandardQuantity { get; set; }

    public int? SettledLocationId { get; set; }

    public string SettledSublocation { get; set; } = string.Empty;

    public bool SettledBringsStock { get; set; }

    /// <summary>
    /// What <see cref="SettledItemId"/> cost as it was first transferred, any VAT in it (docs/adr/0061), of a unit worth
    /// <see cref="SettledCostFactor"/> standard units; null until then, with no price known of it, or from before costs were kept.
    /// </summary>
    public decimal? SettledUnitCost { get; set; }

    /// <summary>How many standard units <see cref="SettledUnitCost"/> is for; null with no cost.</summary>
    public decimal? SettledCostFactor { get; set; }
}
