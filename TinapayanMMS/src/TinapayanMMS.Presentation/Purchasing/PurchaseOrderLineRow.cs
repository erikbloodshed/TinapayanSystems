using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>
/// A purchase order's line, typed straight into its table: the item, one of its units, how many and at what price per
/// one, and its discount (a percentage, or an amount off each unit) (docs/adr/0027); the order's taxing scheme taxes it
/// (docs/adr/0042). Picking the item starts it in its purchasing unit at the supplier's last price (PurchaseOrderForm).
/// </summary>
public sealed class PurchaseOrderLineRow : ObservableRow
{
    /// <summary>The saved line's id; 0 for one typed since.</summary>
    public int LineId { get; init; }

    /// <summary>What's come in against it, in standard units.</summary>
    public decimal Received { get; init; }

    private ReceivingItemChoice? _item;

    public ReceivingItemChoice? Item
    {
        get => _item;
        set
        {
            if (_item?.Id != value?.Id)
            {
                ItemBefore = _item;
            }

            RaiseAndSetIfChanged(ref _item, value);
        }
    }

    /// <summary>The item it had before the one picked last, whose price isn't the new one's.</summary>
    internal ReceivingItemChoice? ItemBefore { get; private set; }

    private UnitOfMeasureDetail? _unit;

    public UnitOfMeasureDetail? Unit
    {
        get => _unit;
        set
        {
            var before = _unit;
            if (!Equals(before, value))
            {
                UnitBefore = before;
            }

            RaiseAndSetIfChanged(ref _unit, value);
        }
    }

    /// <summary>The unit it was in before its last switch, which its price is rescaled from.</summary>
    internal UnitOfMeasureDetail? UnitBefore { get; private set; }

    private decimal? _quantity;

    public decimal? Quantity { get => _quantity; set => SetFigure(ref _quantity, value); }

    private decimal? _unitPrice;

    public decimal? UnitPrice { get => _unitPrice; set => SetFigure(ref _unitPrice, value); }

    private bool _isFilled;

    private decimal? _filled;

    /// <summary>
    /// Whether its price is the one the form filled in, or left blank with none known, which follows the order's supplier and VAT;
    /// one typed, copied or saved stays.
    /// </summary>
    internal bool IsFilled => _isFilled && UnitPrice == _filled;

    /// <summary>Gives it a price the form worked out; none known leaves it blank.</summary>
    internal void Fill(decimal? price)
    {
        _isFilled = true;
        UnitPrice = _filled = price;
    }

    private decimal? _discount;

    /// <summary>A percentage of the price when <see cref="IsDiscountPercent"/>, else an amount off each unit; none for no discount.</summary>
    public decimal? Discount { get => _discount; set => SetFigure(ref _discount, value); }

    private bool _isDiscountPercent;

    public bool IsDiscountPercent
    {
        get => _isDiscountPercent;
        set
        {
            if (RaiseAndSetIfChanged(ref _isDiscountPercent, value))
            {
                RaisePropertyChanged(nameof(Amount));
            }
        }
    }

    /// <summary>Its figures as the order's totals count them.</summary>
    public PricedLine Priced => new(Quantity ?? 0m, UnitPrice ?? 0m, Discount ?? 0m, IsDiscountPercent);

    /// <summary>The line's amount: its quantity times its price less its discount, to the centavo.</summary>
    public decimal? Amount => Quantity is not null && UnitPrice is not null ? PurchaseOrderTotals.Net(Priced) : null;

    public bool IsBlank => Item is null && Quantity is null && UnitPrice is null && Discount is null;

    public PurchaseOrderLineSnapshot ToSnapshot() => new(LineId, Item?.Id, Unit?.Id, Quantity, UnitPrice, Discount, IsDiscountPercent, IsFilled);

    private void SetFigure(ref decimal? field, decimal? value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (RaiseAndSetIfChanged(ref field, value, name))
        {
            RaisePropertyChanged(nameof(Amount));
        }
    }
}

/// <summary>A purchase order's line as an undo step holds it, with whether its price is one the form filled in.</summary>
public sealed record PurchaseOrderLineSnapshot(
    int LineId, int? ItemId, int? UnitId, decimal? Quantity, decimal? UnitPrice, decimal? Discount = null, bool IsDiscountPercent = false,
    bool IsFilled = false);

/// <summary>A purchase order's form as one undo step holds it.</summary>
public sealed record PurchaseOrderFormSnapshot(
    int EditingId, DateOnly OrderedOn, int? SupplierId, DateOnly? ExpectedOn, string Remarks, IReadOnlyList<PurchaseOrderLineSnapshot> Lines,
    PurchaseOrderReceiveSnapshot? Receive = null, int? TaxingSchemeId = null, bool PricesIncludeTax = false,
    bool IsTaxedAnew = false)
    : IFormSnapshot<PurchaseOrderFormSnapshot>
{
    private static readonly PurchaseOrderLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(PurchaseOrderFormSnapshot other) =>
        this with { Lines = NoLines, Receive = null } == other with { Lines = NoLines, Receive = null } && Lines.SequenceEqual(other.Lines)
        && (Receive is null ? other.Receive is null : other.Receive is not null && Receive.ShowsSameAs(other.Receive));

    /// <summary>
    /// As <see cref="ShowsSameAs"/>, but for the blank rows at the bottom of each table (Insert Line with no row picked, a
    /// row typed and emptied again), which Save leaves out: they're an undo step, but no change to save, and no reason to
    /// hold back a Receive.
    /// </summary>
    public bool SavesSameAs(PurchaseOrderFormSnapshot other) =>
        this with { Lines = NoLines, Receive = null } == other with { Lines = NoLines, Receive = null }
        && SavedRows.Same(Lines, other.Lines, static l => l is { ItemId: null, Quantity: null, UnitPrice: null, Discount: null })
        && (Receive is null ? other.Receive is null : other.Receive is not null && Receive.SavesSameAs(other.Receive));
}

/// <summary>A table's rows as Save takes them: all but the blank ones at the bottom, which it leaves out.</summary>
internal static class SavedRows
{
    public static bool Same<T>(IReadOnlyList<T> rows, IReadOnlyList<T> others, Func<T, bool> isBlank) =>
        rows.Take(Kept(rows, isBlank)).SequenceEqual(others.Take(Kept(others, isBlank)));

    private static int Kept<T>(IReadOnlyList<T> rows, Func<T, bool> isBlank)
    {
        var end = rows.Count;
        while (end > 0 && isBlank(rows[end - 1]))
        {
            end--;
        }

        return end;
    }
}

/// <summary>
/// An order's Receive tab as an undo step holds it (docs/adr/0045): the rows of what came, each naming its order line, the
/// day it came and the supplier's DR; none while the order isn't placed.
/// </summary>
public sealed record PurchaseOrderReceiveSnapshot(IReadOnlyList<ReceivedLineSnapshot> Lines)
{
    public bool ShowsSameAs(PurchaseOrderReceiveSnapshot other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Lines.SequenceEqual(other.Lines);
    }

    /// <summary>As <see cref="ShowsSameAs"/>, but for the blank rows at the bottom, which Save leaves out.</summary>
    public bool SavesSameAs(PurchaseOrderReceiveSnapshot other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return SavedRows.Same(Lines, other.Lines, static l => l is { ItemId: null, Quantity: null });
    }
}
