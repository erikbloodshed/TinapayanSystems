using System.Collections.ObjectModel;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.Presentation.SalesOrders;

/// <summary>The sales order form's fields, as typed: kept apart from what the form does with them.</summary>
public sealed partial class SalesOrderForm
{
    private int? _customerId;

    /// <summary>The customer, set by <see cref="PickCustomer"/>, which brings their terms and prices with them.</summary>
    public int? CustomerId
    {
        get => _customerId;
        private set => RaiseAndSetIfChanged(ref _customerId, value);
    }

    private DateOnly _orderDate;

    public DateOnly OrderDate
    {
        get => _orderDate;
        set => RaiseAndSetIfChanged(ref _orderDate, value);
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

    private string _deliveryAddress = string.Empty;

    public string DeliveryAddress
    {
        get => _deliveryAddress;
        set => RaiseAndSetIfChanged(ref _deliveryAddress, value ?? string.Empty);
    }

    private string _customerReference = string.Empty;

    /// <summary>The customer's own reference: their purchase order's number.</summary>
    public string CustomerReference
    {
        get => _customerReference;
        set => RaiseAndSetIfChanged(ref _customerReference, value ?? string.Empty);
    }

    private VatTreatment _vatTreatment;

    public VatTreatment VatTreatment
    {
        get => _vatTreatment;
        set => RaiseAndSetIfChanged(ref _vatTreatment, value);
    }

    private decimal _vatPercent;

    public decimal VatPercent
    {
        get => _vatPercent;
        set => RaiseAndSetIfChanged(ref _vatPercent, value);
    }

    private decimal _scPwdDiscountPercent;

    public decimal ScPwdDiscountPercent
    {
        get => _scPwdDiscountPercent;
        set => RaiseAndSetIfChanged(ref _scPwdDiscountPercent, value);
    }

    private decimal _withholdingTaxPercent;

    public decimal WithholdingTaxPercent
    {
        get => _withholdingTaxPercent;
        set => RaiseAndSetIfChanged(ref _withholdingTaxPercent, value);
    }

    private decimal _orderDiscountPercent;

    /// <summary>A discount on every line but the Senior Citizen's or PWD's, after each line's own.</summary>
    public decimal OrderDiscountPercent
    {
        get => _orderDiscountPercent;
        set => RaiseAndSetIfChanged(ref _orderDiscountPercent, value);
    }

    private ScPwdKind? _scPwdKind;

    public ScPwdKind? ScPwdKind
    {
        get => _scPwdKind;
        set => RaiseAndSetIfChanged(ref _scPwdKind, value);
    }

    private string _scPwdName = string.Empty;

    public string ScPwdName
    {
        get => _scPwdName;
        set => RaiseAndSetIfChanged(ref _scPwdName, value ?? string.Empty);
    }

    private string _scPwdIdNumber = string.Empty;

    public string ScPwdIdNumber
    {
        get => _scPwdIdNumber;
        set => RaiseAndSetIfChanged(ref _scPwdIdNumber, value ?? string.Empty);
    }

    private int _paymentTermsDays;

    public int PaymentTermsDays
    {
        get => _paymentTermsDays;
        set => RaiseAndSetIfChanged(ref _paymentTermsDays, value);
    }

    private string _notes = string.Empty;

    /// <summary>Notes, which a confirmed order's Save still writes.</summary>
    public string Notes
    {
        get => _notes;
        set => RaiseAndSetIfChanged(ref _notes, value ?? string.Empty);
    }

    /// <summary>
    /// The order's lines, in order: typed straight into the table, whose add row (<see cref="NewLine"/>) joins them as it's
    /// typed into, and dragged into order there.
    /// </summary>
    public ObservableCollection<SalesOrderLineRow> Lines { get; } = [];

    private SalesOrderLineRow? _selectedLine;

    /// <summary>The line picked in the table: the one Remove Line takes, and Insert Line puts a line in above.</summary>
    public SalesOrderLineRow? SelectedLine
    {
        get => _selectedLine;
        set => RaiseAndSetIfChanged(ref _selectedLine, value);
    }

    private IReadOnlyList<Product> _productChoices = [];

    /// <summary>What a line's product can be picked from: the active products, and any no longer active a line has.</summary>
    public IReadOnlyList<Product> ProductChoices
    {
        get => _productChoices;
        private set => RaiseAndSetIfChanged(ref _productChoices, value);
    }
}
