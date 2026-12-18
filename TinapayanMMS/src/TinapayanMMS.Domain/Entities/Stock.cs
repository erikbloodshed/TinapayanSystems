using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// An item's lot (docs/adr/0023): its number, its expiry (required when the item tracks expiry), the day it was received
/// and who from. An item, lot number and expiry are unique together. The received lines that brought it in name it
/// (ReceivedLine.LotId); it names none back, so the two tables don't refer to each other in a circle.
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
