using System.Collections.ObjectModel;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.Presentation.Customers;

/// <summary>The customer form's fields, as typed: kept apart from what the form does with them.</summary>
public sealed partial class CustomerForm
{
    private string _code = string.Empty;

    public string Code
    {
        get => _code;
        set => RaiseAndSetIfChanged(ref _code, value ?? string.Empty);
    }

    private string _name = string.Empty;

    public string Name
    {
        get => _name;
        set => RaiseAndSetIfChanged(ref _name, value ?? string.Empty);
    }

    private CustomerKind _kind;

    public CustomerKind Kind
    {
        get => _kind;
        set => RaiseAndSetIfChanged(ref _kind, value);
    }

    private string _tin = string.Empty;

    public string Tin
    {
        get => _tin;
        set => RaiseAndSetIfChanged(ref _tin, value ?? string.Empty);
    }

    private string _businessStyle = string.Empty;

    public string BusinessStyle
    {
        get => _businessStyle;
        set => RaiseAndSetIfChanged(ref _businessStyle, value ?? string.Empty);
    }

    private string _address = string.Empty;

    public string Address
    {
        get => _address;
        set => RaiseAndSetIfChanged(ref _address, value ?? string.Empty);
    }

    private string _contactPerson = string.Empty;

    public string ContactPerson
    {
        get => _contactPerson;
        set => RaiseAndSetIfChanged(ref _contactPerson, value ?? string.Empty);
    }

    private string _phone = string.Empty;

    public string Phone
    {
        get => _phone;
        set => RaiseAndSetIfChanged(ref _phone, value ?? string.Empty);
    }

    private string _email = string.Empty;

    public string Email
    {
        get => _email;
        set => RaiseAndSetIfChanged(ref _email, value ?? string.Empty);
    }

    private VatTreatment _vatTreatment;

    public VatTreatment VatTreatment
    {
        get => _vatTreatment;
        set => RaiseAndSetIfChanged(ref _vatTreatment, value);
    }

    private decimal _withholdingTaxPercent;

    /// <summary>The expanded withholding tax they withhold, as a percent of the sale net of VAT: 1 for goods, 0 for none.</summary>
    public decimal WithholdingTaxPercent
    {
        get => _withholdingTaxPercent;
        set => RaiseAndSetIfChanged(ref _withholdingTaxPercent, value);
    }

    private int _paymentTermsDays;

    public int PaymentTermsDays
    {
        get => _paymentTermsDays;
        set => RaiseAndSetIfChanged(ref _paymentTermsDays, value);
    }

    private decimal? _creditLimit;

    /// <summary>How much they may owe at once; empty for no limit.</summary>
    public decimal? CreditLimit
    {
        get => _creditLimit;
        set => RaiseAndSetIfChanged(ref _creditLimit, value);
    }

    private ScPwdKind? _scPwdKind;

    public ScPwdKind? ScPwdKind
    {
        get => _scPwdKind;
        set => RaiseAndSetIfChanged(ref _scPwdKind, value);
    }

    private string _scPwdIdNumber = string.Empty;

    public string ScPwdIdNumber
    {
        get => _scPwdIdNumber;
        set => RaiseAndSetIfChanged(ref _scPwdIdNumber, value ?? string.Empty);
    }

    private bool _isActive = true;

    /// <summary>Offered for new orders; an inactive customer keeps their orders.</summary>
    public bool IsActive
    {
        get => _isActive;
        set => RaiseAndSetIfChanged(ref _isActive, value);
    }

    private string _notes = string.Empty;

    public string Notes
    {
        get => _notes;
        set => RaiseAndSetIfChanged(ref _notes, value ?? string.Empty);
    }

    /// <summary>The customer's own prices, a product's each, by product name.</summary>
    public ObservableCollection<CustomerPriceRow> Prices { get; } = [];

    private CustomerPriceRow? _selectedPrice;

    public CustomerPriceRow? SelectedPrice
    {
        get => _selectedPrice;
        set => RaiseAndSetIfChanged(ref _selectedPrice, value);
    }

    private Product? _productToPrice;

    /// <summary>The add strip's product: its price starts at the product's own.</summary>
    public Product? ProductToPrice
    {
        get => _productToPrice;
        set => RaiseAndSetIfChanged(ref _productToPrice, value);
    }
}
