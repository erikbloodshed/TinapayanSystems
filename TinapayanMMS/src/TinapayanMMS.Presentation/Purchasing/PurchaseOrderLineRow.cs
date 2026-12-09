using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>
/// A purchase order's line, typed straight into its table: the item, one of its units, how many and at what price per
/// one. Picking the item starts it in its purchasing unit at the supplier's last price (PurchaseOrderForm).
/// </summary>
public sealed class PurchaseOrderLineRow : ObservableRow
{
    /// <summary>The saved line's id; 0 for one typed since.</summary>
    public int LineId { get; init; }

    /// <summary>What's come in against it, in standard units.</summary>
    public decimal Received { get; init; }

    private ReceivingItemChoice? _item;

    public ReceivingItemChoice? Item { get => _item; set => RaiseAndSetIfChanged(ref _item, value); }

    private UnitOfMeasureDetail? _unit;

    public UnitOfMeasureDetail? Unit { get => _unit; set => RaiseAndSetIfChanged(ref _unit, value); }

    private decimal? _quantity;

    public decimal? Quantity
    {
        get => _quantity;
        set
        {
            if (RaiseAndSetIfChanged(ref _quantity, value))
            {
                RaisePropertyChanged(nameof(Amount));
            }
        }
    }

    private decimal? _unitPrice;

    public decimal? UnitPrice
    {
        get => _unitPrice;
        set
        {
            if (RaiseAndSetIfChanged(ref _unitPrice, value))
            {
                RaisePropertyChanged(nameof(Amount));
            }
        }
    }

    /// <summary>The line's amount: its quantity times its price, to the centavo.</summary>
    public decimal? Amount => Quantity is { } q && UnitPrice is { } p ? Math.Round(q * p, 2, MidpointRounding.AwayFromZero) : null;

    public bool IsBlank => Item is null && Quantity is null && UnitPrice is null;

    public PurchaseOrderLineSnapshot ToSnapshot() => new(LineId, Item?.Id, Unit?.Id, Quantity, UnitPrice);
}

/// <summary>A purchase order's line as an undo step holds it.</summary>
public sealed record PurchaseOrderLineSnapshot(int LineId, int? ItemId, int? UnitId, decimal? Quantity, decimal? UnitPrice);

/// <summary>A purchase order's form as one undo step holds it.</summary>
public sealed record PurchaseOrderFormSnapshot(
    int EditingId, DateOnly OrderedOn, int? SupplierId, DateOnly? ExpectedOn, string Remarks, IReadOnlyList<PurchaseOrderLineSnapshot> Lines)
    : IFormSnapshot<PurchaseOrderFormSnapshot>
{
    private static readonly PurchaseOrderLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(PurchaseOrderFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}
