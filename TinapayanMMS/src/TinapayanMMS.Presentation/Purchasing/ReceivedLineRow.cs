using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>
/// A line of a purchase order's Receive tab (docs/adr/0045), typed straight into its table: the order line it brings in, its
/// item, one of its units and how much, the lot and its expiry, where it's put away, the temperature taken, the day it came
/// and the supplier's DR it came on. <see cref="Id"/> is the line as last saved, 0 for one new since. Picking the order line
/// fills in what it starts with (PurchaseOrderForm.FillReceiveRow).
/// </summary>
public sealed class ReceivedLineRow : ObservableRow
{
    /// <summary>The line as last saved; 0 for a row typed since.</summary>
    public int Id { get; init; }

    private int? _orderLineId;

    /// <summary>The purchase order's line it brings in.</summary>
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

    private DateOnly? _receivedOn;

    /// <summary>The day it came (inFlow's Receive Date).</summary>
    public DateOnly? ReceivedOn { get => _receivedOn; set => RaiseAndSetIfChanged(ref _receivedOn, value); }

    private string _reference = string.Empty;

    /// <summary>The supplier's delivery receipt number it came on; a new row takes the row above's, as the day does.</summary>
    public string Reference { get => _reference; set => RaiseAndSetIfChanged(ref _reference, value ?? string.Empty); }

    /// <summary>Nothing picked or typed: a row left so is no line. Its day and DR alone, which it starts with, aren't typing.</summary>
    public bool IsBlank => Item is null && Quantity is null && LotNumber.Length == 0 && ExpiryDate is null;

    /// <summary>How many standard units one of the line's unit is, as its item has it now.</summary>
    public decimal? Factor => Item is { } item && Unit is { } unit ? FactorOf(item, unit.Id) : null;

    internal static decimal? FactorOf(ReceivingItemChoice item, int unitId)
    {
        ArgumentNullException.ThrowIfNull(item);
        return unitId == item.StandardUnitId ? 1m
            : unitId == item.PurchasingUnitId ? item.PurchasingFactor
            : unitId == item.IssuingUnitId ? item.IssuingFactor
            : null;
    }

    public ReceivedLineSnapshot ToSnapshot() =>
        new(Id, Item?.Id, Unit?.Id, Quantity, LotNumber, ExpiryDate, Location?.Id, Sublocation, Temperature, OrderLineId, ReceivedOn, Reference);
}

/// <summary>A line of what came in as an undo step holds it, its picks by id.</summary>
public sealed record ReceivedLineSnapshot(
    int Id, int? ItemId, int? UnitId, decimal? Quantity, string LotNumber, DateOnly? ExpiryDate, int? LocationId, string Sublocation, decimal? Temperature,
    int? OrderLineId = null, DateOnly? ReceivedOn = null, string Reference = "");
