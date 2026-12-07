using System.Collections.Immutable;
using System.Reactive.Subjects;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.Customers;

/// <summary>A customer's form as it stands: what an undo step puts back, and what Save compares.</summary>
public sealed record CustomerFormSnapshot(
    int EditingId,
    string Code,
    string Name,
    CustomerKind Kind,
    string Tin,
    string BusinessStyle,
    string Address,
    string ContactPerson,
    string Phone,
    string Email,
    VatTreatment VatTreatment,
    decimal WithholdingTaxPercent,
    int PaymentTermsDays,
    decimal? CreditLimit,
    ScPwdKind? ScPwdKind,
    string ScPwdIdNumber,
    bool IsActive,
    string Notes,
    ImmutableArray<CustomerPriceSnapshot> Prices) : IFormSnapshot<CustomerFormSnapshot>
{
    public bool ShowsSameAs(CustomerFormSnapshot other) =>
        this with { Prices = [] } == other with { Prices = [] } && Prices.SequenceEqual(other.Prices);
}

/// <summary>
/// One tab of the Customers view: a customer's details (who they are, how VAT applies to them, the withholding tax they
/// withhold, their terms, a regular Senior Citizen's or PWD's card) and their own prices, a product's each, over the
/// product's own on their orders. Edited with undo; a Save is refused over a save since the form opened the customer.
/// </summary>
public sealed partial class CustomerForm : RecordScreenState<CustomerFormSnapshot>, IDisposable, IRecordScreen, ITabForm
{
    public const string NewTitle = "New customer";

    private readonly CustomersState _view;
    private readonly ICustomerRepository _customers;
    private readonly Subject<int?> _picks = new();
    private Customer? _saved;

    internal CustomerForm(CustomersState view, ICustomerRepository customers, ILogger logger)
        : base(logger)
    {
        _view = view;
        _customers = customers;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not (nameof(HasUnsavedChanges) or nameof(TabTitle) or nameof(RecordId)))
            {
                History.RefreshDirty();
            }
        };
        History.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(History.IsDirty))
            {
                RaisePropertyChanged(nameof(HasUnsavedChanges));
            }
        };
        LoadLatest(_picks, (id, _) => LoadIntoFormAsync(id));

        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => History.IsDirty);
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, HeaderTitle, this), () => EditingId != 0);
        AddPriceCommand = new ScreenCommand(() => RunSafelyAsync(AddPrice), () => ProductToPrice is not null);
        RemovePriceCommand = new ScreenCommand(() => RunSafelyAsync(() => AsUndoStep(() => Prices.Remove(SelectedPrice!))), () => SelectedPrice is not null);
        ClearForm();
    }

    public CustomersState View => _view;

    private int _editingId;

    /// <summary>The customer the form holds: 0 for a new one.</summary>
    public int EditingId
    {
        get => _editingId;
        private set
        {
            if (RaiseAndSetIfChanged(ref _editingId, value))
            {
                RaisePropertyChanged(nameof(RecordId));
            }
        }
    }

    public int RecordId => EditingId;

    public string TabTitle => HeaderTitle;

    private string _headerTitle = NewTitle;

    /// <summary>The customer's saved name, or "New customer".</summary>
    public string HeaderTitle
    {
        get => _headerTitle;
        private set
        {
            if (RaiseAndSetIfChanged(ref _headerTitle, value))
            {
                RaisePropertyChanged(nameof(TabTitle));
            }
        }
    }

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    /// <summary>Adds a price for the add strip's product, at the product's own to start with.</summary>
    public ScreenCommand AddPriceCommand { get; }

    /// <summary>Takes the picked price off: the product's own applies again.</summary>
    public ScreenCommand RemovePriceCommand { get; }

    /// <summary>The user picks the customer <paramref name="customerId"/> in the list (or an address): it's read into the form.</summary>
    public void Pick(int? customerId)
    {
        if (customerId != EditingId || customerId is null)
        {
            _picks.OnNext(customerId);
        }
    }

    internal void StartNew()
    {
        ForgetRecordToOpen();
        ClearForm();
    }

    /// <summary>What the form shows as a load sets out.</summary>
    internal sealed class Load
    {
        public int SelectedId { get; init; }

        public bool SavedSince { get; set; }
    }

    internal Load BeginLoad() => new() { SelectedId = EditingId };

    internal void TakeLoad(Load load)
    {
        if (load.SelectedId != 0 && _view.List.Rows.FirstOrDefault(c => c.Id == load.SelectedId) is { } row)
        {
            load.SavedSince = FollowSavedVersion(row.Version);
        }
    }

    internal void EndLoad(Load load)
    {
        if (load.SavedSince)
        {
            _picks.OnNext(load.SelectedId);
        }
        else if (EditingId == 0 && !History.IsDirty)
        {
            // A blank form made before the list was read (the one the view opens on) offered C-0001, which a save of it
            // would find taken: untouched, it offers the code after the highest now.
            ClearForm();
        }

        OpenRecordAskedFor();
    }

    private async Task LoadIntoFormAsync(int? customerId)
    {
        var customer = customerId is { } id ? await _customers.GetAsync(id, CancellationToken.None) : null;
        if (customer is null)
        {
            ClearForm();
            return;
        }

        LoadIntoForm(customer);
    }

    private void LoadIntoForm(Customer customer)
    {
        History.Clear();
        if (customer.Id != EditingId)
        {
            FormVersion++;
        }

        _saved = customer;
        EditingId = customer.Id;
        SavedVersion = customer.Version;
        HeaderTitle = customer.Name;
        Fill(customer);
        _view.FormShowsAnother(this, true);
        History.MarkClean();
    }

    private void ClearForm()
    {
        History.Clear();
        FormVersion++;
        _saved = null;
        EditingId = 0;
        SavedVersion = null;
        HeaderTitle = NewTitle;
        Fill(new Customer { Code = NextCode() });
        _view.FormShowsAnother(this, false);
        History.MarkClean();
    }

    /// <summary>A new customer's code: C- and the next number after the highest such code, from C-0001.</summary>
    private string NextCode()
    {
        var highest = _view.List.Rows
            .Select(c => c.Code.StartsWith("C-", StringComparison.OrdinalIgnoreCase) && int.TryParse(c.Code.AsSpan(2), out var n) ? n : 0)
            .DefaultIfEmpty(0)
            .Max();
        return $"C-{highest + 1:0000}";
    }

    private void Fill(Customer customer)
    {
        Code = customer.Code;
        Name = customer.Name;
        Kind = customer.Kind;
        Tin = customer.Tin ?? string.Empty;
        BusinessStyle = customer.BusinessStyle ?? string.Empty;
        Address = customer.Address ?? string.Empty;
        ContactPerson = customer.ContactPerson ?? string.Empty;
        Phone = customer.Phone ?? string.Empty;
        Email = customer.Email ?? string.Empty;
        VatTreatment = customer.VatTreatment;
        WithholdingTaxPercent = customer.WithholdingTaxPercent;
        PaymentTermsDays = customer.PaymentTermsDays;
        CreditLimit = customer.CreditLimit;
        ScPwdKind = customer.ScPwdKind;
        ScPwdIdNumber = customer.ScPwdIdNumber ?? string.Empty;
        IsActive = customer.IsActive;
        Notes = customer.Notes ?? string.Empty;
        var products = _view.Products.ToDictionary(p => p.Id);
        ReplacePrices(customer.Prices
            .Select(p => products.GetValueOrDefault(p.ProductId) is { } product
                ? new CustomerPriceSnapshot(product.Id, product.Code, product.Name, product.Price, p.Price)
                : new CustomerPriceSnapshot(p.ProductId, string.Empty, $"Product {p.ProductId}", 0m, p.Price))
            .OrderBy(p => p.ProductName, StringComparer.CurrentCultureIgnoreCase));
    }

    private void ReplacePrices(IEnumerable<CustomerPriceSnapshot> prices)
    {
        Prices.Clear();
        foreach (var price in prices)
        {
            Prices.Add(new CustomerPriceRow(price.ProductId, price.ProductCode, price.ProductName, price.ListPrice, price.Price, PriceChanged));
        }

        SelectedPrice = null;
        PriceChanged();
    }

    private void PriceChanged() => History.RefreshDirty();

    private void AddPrice()
    {
        if (ProductToPrice is not { } product)
        {
            return;
        }

        if (Prices.FirstOrDefault(p => p.ProductId == product.Id) is { } existing)
        {
            SelectedPrice = existing;
            ProductToPrice = null;
            return;
        }

        AsUndoStep(() =>
        {
            var row = new CustomerPriceRow(product.Id, product.Code, product.Name, product.Price, product.Price, PriceChanged);
            var at = Prices.TakeWhile(p => StringComparer.CurrentCultureIgnoreCase.Compare(p.ProductName, product.Name) < 0).Count();
            Prices.Insert(at, row);
            SelectedPrice = row;
        });
        PriceChanged();
        ProductToPrice = null;
    }

    private Customer Build() => new()
    {
        Id = EditingId,
        Code = Code,
        Name = Name,
        Kind = Kind,
        Tin = Tin,
        BusinessStyle = BusinessStyle,
        Address = Address,
        ContactPerson = ContactPerson,
        Phone = Phone,
        Email = Email,
        VatTreatment = VatTreatment,
        WithholdingTaxPercent = WithholdingTaxPercent,
        PaymentTermsDays = PaymentTermsDays,
        CreditLimit = CreditLimit,
        ScPwdKind = ScPwdKind,
        ScPwdIdNumber = ScPwdIdNumber,
        IsActive = IsActive,
        Notes = Notes,
        Prices = [.. Prices.Select(p => new CustomerPrice { ProductId = p.ProductId, Price = p.Price })],
        Version = SavedVersionToSend ?? 0,
    };

    private async Task SaveAsync()
    {
        var customer = Build();
        var id = await _customers.SaveAsync(customer, CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        if (await _customers.GetAsync(id, CancellationToken.None) is { } saved)
        {
            LoadIntoForm(saved);
        }

        SuccessMessage = $"{customer.Name} was saved.";
    }

    protected override CustomerFormSnapshot CaptureSnapshot() => new(
        EditingId, Code, Name, Kind, Tin, BusinessStyle, Address, ContactPerson, Phone, Email, VatTreatment, WithholdingTaxPercent,
        PaymentTermsDays, CreditLimit, ScPwdKind, ScPwdIdNumber, IsActive, Notes,
        [.. Prices.Select(p => new CustomerPriceSnapshot(p.ProductId, p.ProductCode, p.ProductName, p.ListPrice, p.Price))]);

    protected override void RestoreSnapshot(CustomerFormSnapshot snapshot, CustomerFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        Code = snapshot.Code;
        Name = snapshot.Name;
        Kind = snapshot.Kind;
        Tin = snapshot.Tin;
        BusinessStyle = snapshot.BusinessStyle;
        Address = snapshot.Address;
        ContactPerson = snapshot.ContactPerson;
        Phone = snapshot.Phone;
        Email = snapshot.Email;
        VatTreatment = snapshot.VatTreatment;
        WithholdingTaxPercent = snapshot.WithholdingTaxPercent;
        PaymentTermsDays = snapshot.PaymentTermsDays;
        CreditLimit = snapshot.CreditLimit;
        ScPwdKind = snapshot.ScPwdKind;
        ScPwdIdNumber = snapshot.ScPwdIdNumber;
        IsActive = snapshot.IsActive;
        Notes = snapshot.Notes;
        ReplacePrices(snapshot.Prices);
    }

    protected override string UnsavedChangesName => Name.Trim().Length == 0 ? "the new customer" : Name.Trim();

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override Task RevertToSavedAsync()
    {
        if (_saved is { } saved)
        {
            LoadIntoForm(saved);
        }
        else
        {
            ClearForm();
        }

        return Task.CompletedTask;
    }

    protected override int? FindRecordByName(string text) => RecordNameMatch.Best(_view.List.Rows, c => c.Name, text)?.Id;

    protected override bool ReplacesShowing(int id) => id != EditingId;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.List.Rows.All(c => c.Id != id))
        {
            return false;
        }

        Pick(id);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose() => _picks.Dispose();
}
