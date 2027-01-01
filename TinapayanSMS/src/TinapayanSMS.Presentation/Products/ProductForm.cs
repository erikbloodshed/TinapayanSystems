using Tinapayan.Shared.Presentation.Screens;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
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
/// <para>
/// A new product takes its code from its category's code format (Settings → Product Categories) as the category is picked: the
/// next number among the products' codes. A code typed over stays; a saved product keeps its code whatever its category,
/// as its orders and TinapayanBMS know it by it.
/// </para>
/// </summary>
public sealed class ProductForm : RecordScreenState<ProductFormSnapshot>, IDisposable, IRecordScreen, ITabForm
{
    public const string NewTitle = "New product";

    private readonly ProductsState _view;
    private readonly IProductRepository _products;
    private readonly IProductCategoryRepository _categories;
    private Product? _saved;

    internal ProductForm(ProductsState view, IProductRepository products, IProductCategoryRepository categories, ILogger logger)
        : base(logger)
    {
        _view = view;
        _products = products;
        _categories = categories;
        CategoryPicker = new AddingPicker<ProductCategory, string>(
            () => EditingCategory, category => AsUndoStep(() => TakeCategory(category?.Name ?? string.Empty)), () => Categories, c => c.Name,
            () => CategorySearchText, text => CategorySearchText = text, AskCodeFormatAsync, AddCategoryAsync, RunSafelyAsync,
            message => SuccessMessage = message, ex => ShowFailure(ex));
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

    /// <summary>The business's code for it: a SKU or a barcode, unique.</summary>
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

    /// <summary>The folder it's listed in, a category's name; empty for Uncategorized. Picked through <see cref="CategoryPicker"/>.</summary>
    public string Category
    {
        get => _category;
        set
        {
            if (RaiseAndSetIfChanged(ref _category, value ?? string.Empty))
            {
                RaisePropertyChanged(nameof(EditingCategory));
            }
        }
    }

    /// <summary>What the Category picker lists: the view's categories, by name.</summary>
    public IReadOnlyList<ProductCategory> Categories => _view.Categories;

    /// <summary>The category the picker shows: the one named <see cref="Category"/>, in any case; null for none.</summary>
    public ProductCategory? EditingCategory => CategoryNamed(Category);

    private string _categorySearchText = string.Empty;

    /// <summary>
    /// What's typed into the Category picker (bound to its Text): settled into a category, or a new one, once the picker
    /// is left (CategoryPicker.CommitAsync).
    /// </summary>
    public string CategorySearchText
    {
        get => _categorySearchText;
        set => RaiseAndSetIfChanged(ref _categorySearchText, value ?? string.Empty);
    }

    /// <summary>The Category picker, which adds a category typed into it, asking its code format.</summary>
    public AddingPicker<ProductCategory, string> CategoryPicker { get; }

    /// <summary>Asks for a line of text (a new category's code format): what's typed, or null when it's cancelled.</summary>
    public Interaction<TextPromptRequest, string?> AskText { get; } = new();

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

        /// <summary>Whether it's a new product whose code is blank or the one its category gave it, before the load.</summary>
        public bool CodeFollowsCategory { get; init; }
    }

    internal Load BeginLoad() => new() { SelectedId = EditingId, CodeFollowsCategory = EditingId == 0 && CodeFollowsCategory() };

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
        else if (load.CodeFollowsCategory && EditingId == 0)
        {
            FollowCategorysCode();
        }

        OpenRecordAskedFor();
    }

    /// <summary>The view's categories were read again: the picker lists them, and shows the form's among them.</summary>
    internal void CategoriesChanged()
    {
        RaisePropertyChanged(nameof(Categories));
        RaisePropertyChanged(nameof(EditingCategory));
    }

    /// <summary>
    /// A category picked: a new product whose code is blank, or still the one its category gave it, takes the next code of
    /// the one picked (none, if it has no code format). One typed over is left as it is, and so is a saved product's.
    /// </summary>
    private void TakeCategory(string category)
    {
        if (EditingId == 0 && CodeFollowsCategory())
        {
            Code = NextCodeIn(category) ?? string.Empty;
        }

        Category = category;
    }

    /// <summary>
    /// After a load, a new product's code that followed its category is the category's next code as it now is: another
    /// PC may have saved a product with it, or Settings changed the code format. No undo puts back the old one.
    /// </summary>
    private void FollowCategorysCode()
    {
        var was = Code;
        var next = NextCodeIn(Category) ?? string.Empty;
        if (next == was)
        {
            return;
        }

        Code = next;
        var category = Category;
        History.RewriteAll(snapshot => snapshot.EditingId == 0 && snapshot.Code == was && IsSameCategory(snapshot.Category, category)
            ? snapshot with { Code = next }
            : snapshot);
    }

    /// <summary>
    /// The code picking <paramref name="category"/> would give the product, which the picker's list shows beside its name:
    /// the list lies over the Code box while it's open. None for a saved product, one whose code was typed over, or a
    /// category with no code format.
    /// </summary>
    public string? CodeIfPicked(ProductCategory category) =>
        EditingId == 0 && CodeFollowsCategory() ? NextCodeIn(category.Name) : null;

    /// <summary>Whether the code is blank, or the one the form's category gives a new product.</summary>
    private bool CodeFollowsCategory() =>
        Code.Trim().Length == 0 || string.Equals(Code.Trim(), NextCodeIn(Category), StringComparison.OrdinalIgnoreCase);

    /// <summary>The code a new product in <paramref name="category"/> takes; null when it has no code format.</summary>
    private string? NextCodeIn(string category) =>
        ProductCategoryRules.NextCode(CategoryNamed(category)?.CodeFormat, _view.List.Rows.Select(p => p.Code));

    private ProductCategory? CategoryNamed(string category) =>
        Categories.FirstOrDefault(c => IsSameCategory(c.Name, category));

    private static bool IsSameCategory(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Asks the code format of a new category named <paramref name="name"/>: empty for none, null when it's cancelled.</summary>
    private Task<string?> AskCodeFormatAsync(string name)
    {
        var suggested = ProductCategoryRules.SuggestFormat(name);
        return AskText.Handle(new TextPromptRequest(
            "New Category",
            "Code Format",
            suggested,
            $"“{name}” is not a category yet. Add it? A new product in it takes its code from its code format, each # a digit: "
                + $"{suggested} gives {ProductCategoryRules.NextCode(suggested, [])}, then the next. Leave it blank to type its products' codes yourself."));
    }

    /// <summary>Saves a new category and reads the categories again: the one saved, as the view now has it.</summary>
    private async Task<ProductCategory?> AddCategoryAsync(string name, string format)
    {
        var added = await _categories.AddAsync(new ProductCategory { Name = name, CodeFormat = format.Trim() }, CancellationToken.None);
        await _view.ReadCategoriesAsync();
        return Categories.FirstOrDefault(c => c.Id == added.Id);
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
