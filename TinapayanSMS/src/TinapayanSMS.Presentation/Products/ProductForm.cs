using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.Products;

/// <summary>A product's form as it stands: what an undo step puts back, and what Save compares.</summary>
public sealed record ProductFormSnapshot(
    int EditingId,
    string Code,
    string Name,
    string Category,
    string Unit,
    decimal Price,
    bool IsVatable,
    bool IsActive,
    int? RmsProductId,
    string Notes) : IFormSnapshot<ProductFormSnapshot>
{
    public bool ShowsSameAs(ProductFormSnapshot other) => this == other;
}

/// <summary>
/// One tab of the Products view: a product's code, name, category, unit and price, whether it's VATable, and the
/// TinapayanRMS product it is, for TinapayanBMS to plan its orders by. A product's form holds no more than its row, so
/// picking one fills it at once. A Save is refused over a save since the form opened it.
/// </summary>
public sealed class ProductForm : RecordScreenState<ProductFormSnapshot>, IDisposable, IRecordScreen, ITabForm
{
    public const string NewTitle = "New product";

    private readonly ProductsState _view;
    private readonly IProductRepository _products;
    private Product? _saved;

    internal ProductForm(ProductsState view, IProductRepository products, ILogger logger)
        : base(logger)
    {
        _view = view;
        _products = products;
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
        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => History.IsDirty);
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, HeaderTitle, this), () => EditingId != 0);
        ClearForm();
    }

    public ProductsState View => _view;

    private int _editingId;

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

    private string _code = string.Empty;

    /// <summary>The shop's code for it: a SKU or a barcode, unique.</summary>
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

    private string _category = string.Empty;

    /// <summary>The folder it's listed in; empty for Uncategorized.</summary>
    public string Category
    {
        get => _category;
        set => RaiseAndSetIfChanged(ref _category, value ?? string.Empty);
    }

    private string _unit = "pc";

    public string Unit
    {
        get => _unit;
        set => RaiseAndSetIfChanged(ref _unit, value ?? string.Empty);
    }

    private decimal _price;

    /// <summary>A unit's price to any customer without one of their own, VAT included when VATable.</summary>
    public decimal Price
    {
        get => _price;
        set => RaiseAndSetIfChanged(ref _price, value);
    }

    private bool _isVatable = true;

    public bool IsVatable
    {
        get => _isVatable;
        set => RaiseAndSetIfChanged(ref _isVatable, value);
    }

    private bool _isActive = true;

    public bool IsActive
    {
        get => _isActive;
        set => RaiseAndSetIfChanged(ref _isActive, value);
    }

    private int? _rmsProductId;

    /// <summary>The TinapayanRMS product it is, by RMS's id; empty for a product sold from stock.</summary>
    public int? RmsProductId
    {
        get => _rmsProductId;
        set => RaiseAndSetIfChanged(ref _rmsProductId, value);
    }

    private string _notes = string.Empty;

    public string Notes
    {
        get => _notes;
        set => RaiseAndSetIfChanged(ref _notes, value ?? string.Empty);
    }

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    /// <summary>The user picks <paramref name="product"/>: it fills the form, unless it's the one showing.</summary>
    public void Pick(Product? product)
    {
        if (product?.Id != EditingId || product is null)
        {
            LoadIntoForm(product);
        }
    }

    internal sealed class Load
    {
        public int SelectedId { get; init; }

        public bool SavedSince { get; set; }
    }

    internal Load BeginLoad() => new() { SelectedId = EditingId };

    internal void TakeLoad(Load load)
    {
        if (load.SelectedId != 0 && _view.List.Rows.FirstOrDefault(p => p.Id == load.SelectedId) is { } row)
        {
            load.SavedSince = FollowSavedVersion(row.Version);
        }
    }

    internal void EndLoad(Load load)
    {
        if (load.SavedSince && _view.List.Rows.FirstOrDefault(p => p.Id == load.SelectedId) is { } savedAgain)
        {
            LoadIntoForm(savedAgain);
        }

        OpenRecordAskedFor();
    }

    internal void StartNew()
    {
        ForgetRecordToOpen();
        ClearForm();
    }

    private void ClearForm()
    {
        History.Clear();
        FormVersion++;
        _saved = null;
        EditingId = 0;
        SavedVersion = null;
        HeaderTitle = NewTitle;
        Fill(new Product());
        _view.FormShowsAnother(this, false);
        History.MarkClean();
    }

    private void LoadIntoForm(Product? product)
    {
        if (product is null)
        {
            ClearForm();
            return;
        }

        History.Clear();
        if (product.Id != EditingId)
        {
            FormVersion++;
        }

        _saved = product;
        EditingId = product.Id;
        SavedVersion = product.Version;
        HeaderTitle = product.Name;
        Fill(product);
        _view.FormShowsAnother(this, true);
        History.MarkClean();
    }

    private void Fill(Product product)
    {
        Code = product.Code;
        Name = product.Name;
        Category = product.Category ?? string.Empty;
        Unit = product.Unit;
        Price = product.Price;
        IsVatable = product.IsVatable;
        IsActive = product.IsActive;
        RmsProductId = product.RmsProductId;
        Notes = product.Notes ?? string.Empty;
    }

    private async Task SaveAsync()
    {
        var product = new Product
        {
            Id = EditingId,
            Code = Code,
            Name = Name,
            Category = Category,
            Unit = Unit,
            Price = Price,
            IsVatable = IsVatable,
            IsActive = IsActive,
            RmsProductId = RmsProductId,
            Notes = Notes,
            Version = SavedVersionToSend ?? 0,
        };
        var id = await _products.SaveAsync(product, CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        LoadIntoForm(_view.List.Rows.FirstOrDefault(p => p.Id == id));
        SuccessMessage = $"{product.Name.Trim()} was saved.";
    }

    protected override ProductFormSnapshot CaptureSnapshot() =>
        new(EditingId, Code, Name, Category, Unit, Price, IsVatable, IsActive, RmsProductId, Notes);

    protected override void RestoreSnapshot(ProductFormSnapshot snapshot, ProductFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        Code = snapshot.Code;
        Name = snapshot.Name;
        Category = snapshot.Category;
        Unit = snapshot.Unit;
        Price = snapshot.Price;
        IsVatable = snapshot.IsVatable;
        IsActive = snapshot.IsActive;
        RmsProductId = snapshot.RmsProductId;
        Notes = snapshot.Notes;
    }

    protected override string UnsavedChangesName => Name.Trim().Length == 0 ? "the new product" : Name.Trim();

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override Task RevertToSavedAsync()
    {
        LoadIntoForm(_saved);
        return Task.CompletedTask;
    }

    protected override int? FindRecordByName(string text) => RecordNameMatch.Best(_view.List.Rows, p => p.Name, text)?.Id;

    protected override bool ReplacesShowing(int id) => id != EditingId;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.List.Rows.FirstOrDefault(p => p.Id == id) is not { } product)
        {
            return false;
        }

        Pick(product);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose()
    {
    }
}
