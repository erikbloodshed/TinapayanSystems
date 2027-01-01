using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// How much of an item is at a location and sublocation ('' for none), in standard units, never below 0 unless the business
/// allows it (docs/adr/0022). An item has one a place: stock is kept by place, with no lots (docs/adr/0049). Written by
/// StockPoster alone.
/// </summary>
public sealed class StockLevel
{
    public long Id { get; set; }

    public int ItemId { get; set; }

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

    public decimal Quantity { get; set; }

    public int? FromLocationId { get; set; }

    public string? FromSublocation { get; set; }

    public int? ToLocationId { get; set; }

    public string? ToSublocation { get; set; }

    /// <summary>The department, on a material transfer or a return to storage (docs/adr/0026, 0050).</summary>
    public int? DepartmentId { get; set; }

    /// <summary>The form's series: RR, MIS, RTS…</summary>
    public string FormType { get; set; } = string.Empty;

    public int FormId { get; set; }

    public string FormNumber { get; set; } = string.Empty;

    public int UserId { get; set; }

    public string? Remarks { get; set; }
}
