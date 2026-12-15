using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Suppliers;

/// <summary>
/// The Suppliers screen: the suppliers down the left, the one picked in a form beside them. A supplier who isn't used any
/// more is made inactive, never deleted, so its receipts keep its name. Another PC's save shows in the list at once, and
/// in the form only while nothing is typed there (docs/adr/0012).
/// </summary>
public sealed class SuppliersState : ScreenState
{
    private readonly ISupplierEditor _editor;
    private readonly IItemQueries _items;
    private readonly ITaxingSchemeEditor _schemes;

    public SuppliersState(ISupplierEditor editor, IItemQueries items, ITaxingSchemeEditor schemes, ILogger logger)
        : base(logger)
    {
        _editor = editor;
        _items = items;
        _schemes = schemes;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(StartNew);
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => HasEdits);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand NewCommand { get; }

    public ScreenCommand SaveCommand { get; }

    private IReadOnlyList<SupplierDetail> _suppliers = [];

    public IReadOnlyList<SupplierDetail> Suppliers
    {
        get => _suppliers;
        private set => RaiseAndSetIfChanged(ref _suppliers, value);
    }

    private bool _showInactive;

    /// <summary>Whether the list shows the inactive suppliers too.</summary>
    public bool ShowInactive
    {
        get => _showInactive;
        set => RaiseAndSetIfChanged(ref _showInactive, value);
    }

    public IEnumerable<SupplierDetail> Listed => Suppliers.Where(s => ShowInactive || s.IsActive || s.Id == Picked?.Id);

    private IReadOnlyList<SupplierCatalogLine> _catalog = [];

    /// <summary>The items the picked supplier sells, as each item's Suppliers table lists it.</summary>
    public IReadOnlyList<SupplierCatalogLine> Catalog
    {
        get => _catalog;
        private set => RaiseAndSetIfChanged(ref _catalog, value);
    }

    private SupplierDetail? _picked;

    public SupplierDetail? Picked
    {
        get => _picked;
        private set => RaiseAndSetIfChanged(ref _picked, value);
    }

    private string _name = string.Empty;

    public string Name
    {
        get => _name;
        set => RaiseAndSetIfChanged(ref _name, value ?? string.Empty);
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

    private string _address = string.Empty;

    public string Address
    {
        get => _address;
        set => RaiseAndSetIfChanged(ref _address, value ?? string.Empty);
    }

    private string _tin = string.Empty;

    public string Tin
    {
        get => _tin;
        set => RaiseAndSetIfChanged(ref _tin, value ?? string.Empty);
    }

    private string _terms = string.Empty;

    public string Terms
    {
        get => _terms;
        set => RaiseAndSetIfChanged(ref _terms, value ?? string.Empty);
    }

    private decimal? _leadTimeDays;

    public decimal? LeadTimeDays
    {
        get => _leadTimeDays;
        set => RaiseAndSetIfChanged(ref _leadTimeDays, value);
    }

    private string _remarks = string.Empty;

    public string Remarks
    {
        get => _remarks;
        set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty);
    }

    private IReadOnlyList<TaxingSchemeDetail> _taxingSchemes = [];

    /// <summary>Settings → Taxing Schemes, as the supplier's scheme picks from it.</summary>
    public IReadOnlyList<TaxingSchemeDetail> TaxingSchemes
    {
        get => _taxingSchemes;
        private set => RaiseAndSetIfChanged(ref _taxingSchemes, value);
    }

    private TaxingSchemeDetail? _taxingScheme;

    /// <summary>The taxing scheme their purchase orders start with (docs/adr/0042); none leaves it to be picked on each.</summary>
    public TaxingSchemeDetail? TaxingScheme
    {
        get => _taxingScheme;
        set => RaiseAndSetIfChanged(ref _taxingScheme, value);
    }

    /// <summary>The schemes the supplier can be put on: those in use, and the one they have.</summary>
    public IEnumerable<TaxingSchemeDetail> TaxingSchemeChoices => TaxingSchemes.Where(t => t.IsActive || t.Id == TaxingScheme?.Id);

    private bool _isActive = true;

    public bool IsActive
    {
        get => _isActive;
        set => RaiseAndSetIfChanged(ref _isActive, value);
    }

    public bool HasEdits => Picked is { } picked ? Typed(picked.Id, picked.UpdatedAt) != picked : Typed(0, null) != Blank;

    private static readonly SupplierDetail Blank = new(0, string.Empty, null, null, null, null, null, null, null, null, true, null);

    /// <summary>Opens <paramref name="id"/>'s supplier in the form, as the screen's address names it.</summary>
    public void PickById(int id)
    {
        if (Suppliers.FirstOrDefault(s => s.Id == id) is { } supplier)
        {
            Pick(supplier);
        }
    }

    public void Pick(SupplierDetail supplier)
    {
        Picked = supplier;
        Name = supplier.Name;
        ContactPerson = supplier.ContactPerson ?? string.Empty;
        Phone = supplier.Phone ?? string.Empty;
        Email = supplier.Email ?? string.Empty;
        Address = supplier.Address ?? string.Empty;
        Tin = supplier.Tin ?? string.Empty;
        Terms = supplier.Terms ?? string.Empty;
        LeadTimeDays = supplier.LeadTimeDays;
        Remarks = supplier.Remarks ?? string.Empty;
        TaxingScheme = TaxingSchemes.FirstOrDefault(t => t.Id == supplier.TaxingSchemeId);
        IsActive = supplier.IsActive;
        Catalog = [];
        if (supplier.Id != 0)
        {
            _ = RunSafelyAsync(async () => Catalog = await _items.GetCatalogAsync(supplier.Id, CancellationToken.None));
        }
    }

    private void StartNew()
    {
        Pick(Blank);
        Picked = null;
    }

    // The form as typed, each field as it's kept: trimmed, an empty one as none.
    private SupplierDetail Typed(int id, DateTime? updatedAt) => new(
        id, Name.Trim(), Kept(ContactPerson), Kept(Phone), Kept(Email), Kept(Address), Kept(Tin), Kept(Terms),
        LeadTimeDays is { } days && days == decimal.Truncate(days) && days is >= -1 and <= 36500 ? (int)days : LeadTimeDays is null ? null : -1,
        Kept(Remarks), IsActive, updatedAt, TaxingScheme?.Id);

    private static string? Kept(string typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();

    private async Task LoadAsync()
    {
        TaxingSchemes = await _schemes.GetAllAsync(CancellationToken.None);
        TaxingScheme = TaxingScheme is { } scheme ? TaxingSchemes.FirstOrDefault(t => t.Id == scheme.Id) : null;
        Suppliers = await _editor.ListAsync(CancellationToken.None);
        if (Picked is { } picked && !HasEdits && Suppliers.FirstOrDefault(s => s.Id == picked.Id) is { } fresh)
        {
            Pick(fresh);
        }
    }

    private async Task SaveAsync()
    {
        var picked = Picked;
        var id = await _editor.SaveAsync(
            new SupplierSaveRequest(Typed(picked?.Id ?? 0, null), picked is null ? null : SavedVersionRules.OpenedAs(picked.UpdatedAt)),
            CancellationToken.None);
        Suppliers = await _editor.ListAsync(CancellationToken.None);
        Pick(Suppliers.Single(s => s.Id == id));
        SuccessMessage = $"{Name} is saved.";
    }
}
