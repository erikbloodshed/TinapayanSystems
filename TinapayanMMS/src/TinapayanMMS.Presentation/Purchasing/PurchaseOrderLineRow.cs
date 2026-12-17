using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Presentation.Receiving;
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

    public ReceivingItemChoice? Item { get => _item; set => RaiseAndSetIfChanged(ref _item, value); }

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

    public PurchaseOrderLineSnapshot ToSnapshot() => new(LineId, Item?.Id, Unit?.Id, Quantity, UnitPrice, Discount, IsDiscountPercent);

    private void SetFigure(ref decimal? field, decimal? value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (RaiseAndSetIfChanged(ref field, value, name))
        {
            RaisePropertyChanged(nameof(Amount));
        }
    }
}

/// <summary>A purchase order's line as an undo step holds it.</summary>
public sealed record PurchaseOrderLineSnapshot(
    int LineId, int? ItemId, int? UnitId, decimal? Quantity, decimal? UnitPrice, decimal? Discount = null, bool IsDiscountPercent = false);

/// <summary>A purchase order's form as one undo step holds it.</summary>
public sealed record PurchaseOrderFormSnapshot(
    int EditingId, DateOnly OrderedOn, int? SupplierId, DateOnly? ExpectedOn, string Remarks, IReadOnlyList<PurchaseOrderLineSnapshot> Lines,
    int? LocationId = null, string SupplierReference = "", PurchaseOrderReceiveSnapshot? Receive = null, PurchaseOrderReturnSnapshot? Return = null,
    int? TaxingSchemeId = null)
    : IFormSnapshot<PurchaseOrderFormSnapshot>
{
    private static readonly PurchaseOrderLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(PurchaseOrderFormSnapshot other) =>
        this with { Lines = NoLines, Receive = null, Return = null } == other with { Lines = NoLines, Receive = null, Return = null } && Lines.SequenceEqual(other.Lines)
        && (Receive is null ? other.Receive is null : other.Receive is not null && Receive.ShowsSameAs(other.Receive))
        && (Return is null ? other.Return is null : other.Return is not null && Return.ShowsSameAs(other.Return));

    /// <summary>
    /// As <see cref="ShowsSameAs"/>, but for the blank rows at the bottom of each table (Insert Line with no row picked, a
    /// row typed and emptied again), which Save leaves out: they're an undo step, but no change to save, and no reason to
    /// hold back a Receive or a Return.
    /// </summary>
    public bool SavesSameAs(PurchaseOrderFormSnapshot other) =>
        this with { Lines = NoLines, Receive = null, Return = null } == other with { Lines = NoLines, Receive = null, Return = null }
        && SavedRows.Same(Lines, other.Lines, static l => l is { ItemId: null, Quantity: null, UnitPrice: null, Discount: null })
        && (Receive is null ? other.Receive is null : other.Receive is not null && Receive.SavesSameAs(other.Receive))
        && (Return is null ? other.Return is null : other.Return is not null && Return.SavesSameAs(other.Return));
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
/// An order's Return tab as an undo step holds it (docs/adr/0027): the rows going back, each on its own day and for its own
/// reason; none until something has come against the order.
/// </summary>
public sealed record PurchaseOrderReturnSnapshot(IReadOnlyList<PurchaseOrderReturnLineSnapshot> Lines)
{
    public bool ShowsSameAs(PurchaseOrderReturnSnapshot other) => Lines.SequenceEqual(other.Lines);

    /// <summary>As <see cref="ShowsSameAs"/>, but for the blank rows at the bottom, which Save leaves out.</summary>
    public bool SavesSameAs(PurchaseOrderReturnSnapshot other) => SavedRows.Same(Lines, other.Lines, static l => l is { ReceiptLineId: null, Quantity: null });
}

/// <summary>
/// A row going back as an undo step holds it: the receipt line whose goods go, the place they go from, how much, the day
/// and why.
/// </summary>
public sealed record PurchaseOrderReturnLineSnapshot(
    int? ReceiptLineId, int LocationId, string Sublocation, decimal? Quantity, DateOnly? ReturnedOn = null, string Reason = "");

/// <summary>
/// A line of an order's Return tab, typed straight into its table: the receipt line whose lot goes back, at a place it's at,
/// how much, in the item's standard unit, the day it goes back and why.
/// </summary>
public sealed class PurchaseOrderReturnRow : ObservableRow
{
    private int? _receiptLineId;

    public int? ReceiptLineId { get => _receiptLineId; set => RaiseAndSetIfChanged(ref _receiptLineId, value); }

    private int _locationId;

    public int LocationId { get => _locationId; set => RaiseAndSetIfChanged(ref _locationId, value); }

    private string _sublocation = string.Empty;

    public string Sublocation { get => _sublocation; set => RaiseAndSetIfChanged(ref _sublocation, value ?? string.Empty); }

    private decimal? _quantity;

    public decimal? Quantity { get => _quantity; set => RaiseAndSetIfChanged(ref _quantity, value); }

    private DateOnly? _returnedOn;

    /// <summary>The day it goes back: its RTV's date when it's returned.</summary>
    public DateOnly? ReturnedOn { get => _returnedOn; set => RaiseAndSetIfChanged(ref _returnedOn, value); }

    private string _reason = string.Empty;

    /// <summary>Why it goes back, for the supplier: its RTV's reason, needed to return it.</summary>
    public string Reason { get => _reason; set => RaiseAndSetIfChanged(ref _reason, value ?? string.Empty); }

    /// <summary>Nothing picked or typed: a row left so is no line. Its day and reason alone, which it starts with, aren't typing.</summary>
    public bool IsBlank => ReceiptLineId is null && Quantity is null;

    public PurchaseOrderReturnLineSnapshot ToSnapshot() => new(ReceiptLineId, LocationId, Sublocation, Quantity, ReturnedOn, Reason);
}

/// <summary>
/// An order's Receive tab as an undo step holds it (docs/adr/0027): the supplier's reference, and the rows to receive, each
/// naming its order line and the day it came; none while the order isn't placed.
/// </summary>
public sealed record PurchaseOrderReceiveSnapshot(string Reference, IReadOnlyList<ReceiptLineSnapshot> Lines)
{
    private static readonly ReceiptLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(PurchaseOrderReceiveSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);

    /// <summary>As <see cref="ShowsSameAs"/>, but for the blank rows at the bottom, which Save leaves out.</summary>
    public bool SavesSameAs(PurchaseOrderReceiveSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines }
        && SavedRows.Same(Lines, other.Lines, static l => l is { ItemId: null, Quantity: null, LotNumber.Length: 0, ExpiryDate: null });
}
