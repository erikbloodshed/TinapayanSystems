using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Receiving;

/// <summary>
/// A line of a purchase order's Receive tab, typed straight into its table: the order line it brings in, its item, one of
/// its units and how much, the lot and its expiry, where it's put away, the temperature taken, and whether it was
/// rejected and why. Picking the order line fills in what it starts with (PurchaseOrderForm.FillReceiveRow).
/// </summary>
public sealed class ReceiptLineRow : ObservableRow
{
    private int? _orderLineId;

    /// <summary>The purchase order's line it brings in, on a receipt against one.</summary>
    public int? OrderLineId { get => _orderLineId; set => RaiseAndSetIfChanged(ref _orderLineId, value); }

    private ReceivingItemChoice? _item;

    public ReceivingItemChoice? Item { get => _item; set => RaiseAndSetIfChanged(ref _item, value); }

    private UnitOfMeasureDetail? _unit;

    public UnitOfMeasureDetail? Unit { get => _unit; set => RaiseAndSetIfChanged(ref _unit, value); }

    private decimal? _quantity;

    public decimal? Quantity { get => _quantity; set => RaiseAndSetIfChanged(ref _quantity, value); }

    private string _lotNumber = string.Empty;

    public string LotNumber { get => _lotNumber; set => RaiseAndSetIfChanged(ref _lotNumber, value ?? string.Empty); }

    private DateOnly? _expiryDate;

    public DateOnly? ExpiryDate { get => _expiryDate; set => RaiseAndSetIfChanged(ref _expiryDate, value); }

    private LocationDetail? _location;

    public LocationDetail? Location { get => _location; set => RaiseAndSetIfChanged(ref _location, value); }

    private string _sublocation = string.Empty;

    public string Sublocation { get => _sublocation; set => RaiseAndSetIfChanged(ref _sublocation, value ?? string.Empty); }

    private decimal? _temperature;

    public decimal? Temperature { get => _temperature; set => RaiseAndSetIfChanged(ref _temperature, value); }

    private bool _isRejected;

    public bool IsRejected { get => _isRejected; set => RaiseAndSetIfChanged(ref _isRejected, value); }

    private string _rejectReason = string.Empty;

    public string RejectReason { get => _rejectReason; set => RaiseAndSetIfChanged(ref _rejectReason, value ?? string.Empty); }

    /// <summary>Nothing picked or typed: a row left so is no line.</summary>
    public bool IsBlank => Item is null && Quantity is null && LotNumber.Length == 0 && ExpiryDate is null;

    /// <summary>How many standard units one of the line's unit is, as its item has it now.</summary>
    public decimal? Factor => Item is { } item && Unit is { } unit ? ReceiptLineRow.FactorOf(item, unit.Id) : null;

    internal static decimal? FactorOf(ReceivingItemChoice item, int unitId) =>
        unitId == item.StandardUnitId ? 1m
        : unitId == item.PurchasingUnitId ? item.PurchasingFactor
        : unitId == item.IssuingUnitId ? item.IssuingFactor
        : null;

    public ReceiptLineSnapshot ToSnapshot() =>
        new(Item?.Id, Unit?.Id, Quantity, LotNumber, ExpiryDate, Location?.Id, Sublocation, Temperature, IsRejected, RejectReason, OrderLineId);
}

/// <summary>A receipt's line as an undo step holds it, its picks by id.</summary>
public sealed record ReceiptLineSnapshot(
    int? ItemId, int? UnitId, decimal? Quantity, string LotNumber, DateOnly? ExpiryDate, int? LocationId, string Sublocation, decimal? Temperature, bool IsRejected, string RejectReason,
    int? OrderLineId = null);

/// <summary>A receipt's form as one undo step holds it: which receipt, its header and its lines in order.</summary>
public sealed record ReceiptFormSnapshot(
    int EditingId, DateOnly ReceivedOn, int? SupplierId, string Reference, string Remarks, IReadOnlyList<ReceiptLineSnapshot> Lines)
    : IFormSnapshot<ReceiptFormSnapshot>
{
    private static readonly ReceiptLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(ReceiptFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}
