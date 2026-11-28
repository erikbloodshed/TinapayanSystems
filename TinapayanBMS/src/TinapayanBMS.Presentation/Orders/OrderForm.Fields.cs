using System.Collections.ObjectModel;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Presentation.Orders;

/// <summary>The order form's fields, as typed: kept apart from what the form does with them.</summary>
public sealed partial class OrderForm
{
    private OrderKind _kind;

    public OrderKind Kind
    {
        get => _kind;
        set => RaiseAndSetIfChanged(ref _kind, value);
    }

    private int? _storeId;

    public int? StoreId
    {
        get => _storeId;
        set => RaiseAndSetIfChanged(ref _storeId, value);
    }

    private string _orderNumber = string.Empty;

    /// <summary>The store's own number for the order.</summary>
    public string OrderNumber
    {
        get => _orderNumber;
        set => RaiseAndSetIfChanged(ref _orderNumber, value ?? string.Empty);
    }

    private string _customerName = string.Empty;

    public string CustomerName
    {
        get => _customerName;
        set => RaiseAndSetIfChanged(ref _customerName, value ?? string.Empty);
    }

    private DateTime _receivedAt;

    /// <summary>When it reached the Production Planner.</summary>
    public DateTime ReceivedAt
    {
        get => _receivedAt;
        set => RaiseAndSetIfChanged(ref _receivedAt, value);
    }

    private DateOnly _neededOn;

    public DateOnly NeededOn
    {
        get => _neededOn;
        set => RaiseAndSetIfChanged(ref _neededOn, value);
    }

    private TimeOnly? _neededAt;

    public TimeOnly? NeededAt
    {
        get => _neededAt;
        set => RaiseAndSetIfChanged(ref _neededAt, value);
    }

    private Fulfillment _fulfillment;

    public Fulfillment Fulfillment
    {
        get => _fulfillment;
        set => RaiseAndSetIfChanged(ref _fulfillment, value);
    }

    private string _notes = string.Empty;

    public string Notes
    {
        get => _notes;
        set => RaiseAndSetIfChanged(ref _notes, value ?? string.Empty);
    }

    private QaDecision _qaDecision;

    public QaDecision QaDecision
    {
        get => _qaDecision;
        set => RaiseAndSetIfChanged(ref _qaDecision, value);
    }

    private string _qaConditions = string.Empty;

    public string QaConditions
    {
        get => _qaConditions;
        set => RaiseAndSetIfChanged(ref _qaConditions, value ?? string.Empty);
    }

    private string _qaDecidedBy = string.Empty;

    public string QaDecidedBy
    {
        get => _qaDecidedBy;
        set => RaiseAndSetIfChanged(ref _qaDecidedBy, value ?? string.Empty);
    }

    /// <summary>The order's products and quantities.</summary>
    public ObservableCollection<OrderLineRow> Lines { get; } = [];

    private OrderLineRow? _selectedLine;

    public OrderLineRow? SelectedLine
    {
        get => _selectedLine;
        set => RaiseAndSetIfChanged(ref _selectedLine, value);
    }

    private RmsProduct? _productToAdd;

    /// <summary>The add strip's product, from the current product list.</summary>
    public RmsProduct? ProductToAdd
    {
        get => _productToAdd;
        set => RaiseAndSetIfChanged(ref _productToAdd, value);
    }

    private decimal _quantityToAdd = 1m;

    public decimal QuantityToAdd
    {
        get => _quantityToAdd;
        set => RaiseAndSetIfChanged(ref _quantityToAdd, value);
    }
}
