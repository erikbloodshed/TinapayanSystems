namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A release, MIS (docs/adr/0024): materials issued from stock with its requisition (docs/adr/0041), posted at once and never
/// changed after. Each line takes a lot from a place; together they count against the requisition's lines.
/// </summary>
public sealed class Release
{
    public const int ReceivedByMaxLength = 100;
    public const int RemarksMaxLength = 500;

    public int Id { get; set; }

    /// <summary>MIS-YYYY-####.</summary>
    public string Number { get; set; } = string.Empty;

    public int RequisitionId { get; set; }

    public DateOnly ReleasedOn { get; set; }

    /// <summary>The requisition's department, kept on the release and its movements.</summary>
    public int DepartmentId { get; set; }

    /// <summary>Who took the materials from the warehouse, by name.</summary>
    public string ReceivedBy { get; set; } = string.Empty;

    public string? Remarks { get; set; }

    public int PostedByUserId { get; set; }

    public DateTime PostedAt { get; set; }

    public List<ReleaseLine> Lines { get; set; } = [];
}

/// <summary>A release's line: a lot of an item from a place, in standard units, against one of the requisition's lines.</summary>
public sealed class ReleaseLine
{
    public int Id { get; set; }

    public int ReleaseId { get; set; }

    public int SortOrder { get; set; }

    public int RequisitionLineId { get; set; }

    public int ItemId { get; set; }

    /// <summary>
    /// The lot taken; null for a non-stocked item's line (docs/adr/0047), released from the requisition's issue-from
    /// location with no sublocation, which takes nothing out of stock.
    /// </summary>
    public int? LotId { get; set; }

    public int LocationId { get; set; }

    public string Sublocation { get; set; } = string.Empty;

    /// <summary>How much, in the item's standard unit.</summary>
    public decimal Quantity { get; set; }
}

/// <summary>
/// A return to stores, RTS (docs/adr/0024): what a department didn't use, back to the lot and place it was released from;
/// never more than was released on a line, less what came back before. A draft until posted, then never changed.
/// </summary>
public sealed class StoresReturn
{
    public const int RemarksMaxLength = 500;

    public int Id { get; set; }

    /// <summary>RTS-YYYY-####, given as it's posted; null for a draft.</summary>
    public string? Number { get; set; }

    /// <summary>The id another app gave it as it sent it (docs/adr/0038); null for one made here.</summary>
    public Guid? SourceId { get; set; }

    public Enums.ReceiptStatus Status { get; set; }

    public DateOnly ReturnedOn { get; set; }

    /// <summary>The department the materials were released to.</summary>
    public int DepartmentId { get; set; }

    public string? Remarks { get; set; }

    public int CreatedByUserId { get; set; }

    public int? PostedByUserId { get; set; }

    public DateTime? PostedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public List<StoresReturnLine> Lines { get; set; } = [];
}

/// <summary>A return's line: how much of a release's line comes back, in standard units, to its lot and place.</summary>
public sealed class StoresReturnLine
{
    public int Id { get; set; }

    public int StoresReturnId { get; set; }

    public int SortOrder { get; set; }

    public int ReleaseLineId { get; set; }

    public int ItemId { get; set; }

    public int LotId { get; set; }

    public int LocationId { get; set; }

    public string Sublocation { get; set; } = string.Empty;

    public decimal Quantity { get; set; }
}
