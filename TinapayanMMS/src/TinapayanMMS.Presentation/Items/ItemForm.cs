using System.Collections.ObjectModel;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Items;

/// <summary>
/// One tab of the Items view (ItemsState): an item's form, saved or new, with its own undo and redo (RecordScreenState). A
/// pick shows the list's copy at once and reads the rest (its units, place, expiry and suppliers) after; until it arrives
/// nothing is recorded or saved (AreDetailsReady). The view's load merges in, keeping what's typed: another PC's save shows
/// while nothing is typed, and otherwise Save is refused over it (docs/adr/0012). TinapayanRMS's RawMaterialForm, without
/// the costing.
/// </summary>
public sealed partial class ItemForm : RecordScreenState<ItemFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    private readonly ItemsState _view;
    private readonly IItemQueries _queries;
    private readonly IItemEditor _editor;
    private readonly IStockQueries _stock;
    private readonly BehaviorSubject<ItemSummary?> _picks = new(null);

    internal ItemForm(ItemsState view, IItemQueries queries, IItemEditor editor, IStockQueries stock, ILogger logger)
        : base(logger)
    {
        _view = view;
        _queries = queries;
        _editor = editor;
        _stock = stock;
        NewSupplierRow = () => Watched(new CatalogRow());
        CategoryPicker = new CategoryPicker<Choice>(
            () => Category, category => AsUndoStep(() => Category = category), () => Choices.Categories, c => c.Name,
            () => CategorySearchText, text => CategorySearchText = text, async typed => await PromptForNewCategory.Handle(typed),
            _view.AddCategoryAsync, RunSafelyAsync, message => SuccessMessage = message, ex => ShowFailure(ex));

        // Save offers itself as soon as the form holds something the saved item doesn't: measured on every change.
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not (nameof(HasUnsavedChanges) or nameof(TabTitle)))
            {
                History.RefreshDirty();
            }
        };
        WatchForSave(Suppliers);
        History.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(History.IsDirty))
            {
                RaisePropertyChanged(nameof(HasUnsavedChanges));
            }
        };

        // A newer pick cancels an older one still reading (LoadLatest), so a quick second pick never shows the first's.
        LoadLatest(_picks, LoadDetailsAsync);

        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => History.IsDirty && AreDetailsReady);
        DeleteCommand = ScreenCommand.Of(() => { }, () => false);
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveSupplierCommand = ScreenCommand.Of(() => Suppliers.Remove(SelectedSupplier!), () => SelectedSupplier is not null);
    }

    public ItemsState View => _view;

    public ItemChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    /// <summary>Items aren't deleted (made inactive instead): nothing to do, for the Vim keys' :delete.</summary>
    public ScreenCommand DeleteCommand { get; }

    /// <summary>Don't keep what's typed: the item as last saved, read again.</summary>
    public ScreenCommand RevertCommand { get; }

    public ScreenCommand RemoveSupplierCommand { get; }

    public int RecordId => SelectedItem?.Id ?? EditingId;

    public string TabTitle => !string.IsNullOrWhiteSpace(Name) ? Name.Trim() : SelectedItem?.Name ?? "New item";

    private ItemSummary? _selectedItem;

    /// <summary>The saved item the form is about; null for a new one. Only a pick loads it into the form.</summary>
    public ItemSummary? SelectedItem
    {
        get => _selectedItem;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selectedItem, value))
            {
                RaisePropertyChanged(nameof(RecordId));
                RaisePropertyChanged(nameof(TabTitle));
                _view.FormShowsAnother(this, value is not null);
                History.RefreshDirty();
            }
        }
    }

    private int _editingId;

    /// <summary>The item the form holds: 0 for a new one, or a copy, not saved yet.</summary>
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

    private bool _areDetailsReady = true;

    /// <summary>False from a pick until its details arrive: nothing is recorded, and Save waits.</summary>
    public bool AreDetailsReady
    {
        get => _areDetailsReady;
        private set => RaiseAndSetIfChanged(ref _areDetailsReady, value);
    }

    private ItemDetail? _saved;

    private string _code = string.Empty;

    public string Code { get => _code; set => RaiseAndSetIfChanged(ref _code, value ?? string.Empty); }

    private string _nextCode = string.Empty;

    /// <summary>The code a new item takes from its category when Code is left empty.</summary>
    public string NextCode { get => _nextCode; private set => RaiseAndSetIfChanged(ref _nextCode, value); }

    private string _name = string.Empty;

    public string Name
    {
        get => _name;
        set
        {
            if (RaiseAndSetIfChanged(ref _name, value ?? string.Empty))
            {
                RaisePropertyChanged(nameof(TabTitle));
            }
        }
    }

    private string _description = string.Empty;

    public string Description { get => _description; set => RaiseAndSetIfChanged(ref _description, value ?? string.Empty); }

    private Choice? _category;

    public Choice? Category
    {
        get => _category;
        set
        {
            if (RaiseAndSetIfChanged(ref _category, value) && EditingId == 0 && !IsBusyApplying)
            {
                _ = RunSafelyAsync(ShowNextCodeAsync);
            }
        }
    }

    /// <summary>The Category picker: a name typed that isn't a category yet is offered as a new one.</summary>
    public CategoryPicker<Choice> CategoryPicker { get; }

    /// <summary>What's typed into the Category picker, which it settles as it's left (CategoryPicker).</summary>
    public string CategorySearchText { get; set; } = string.Empty;

    /// <summary>Asks whether to add a category of the name typed, starting with it: the name to add, or null if cancelled.</summary>
    public Interaction<string, string?> PromptForNewCategory { get; } = new();

    private UnitOfMeasureDetail? _standardUnit;

    public UnitOfMeasureDetail? StandardUnit
    {
        get => _standardUnit;
        set
        {
            var before = _standardUnit;
            if (RaiseAndSetIfChanged(ref _standardUnit, value))
            {
                // What one tin weighs isn't what a case does: typed again for the unit picked.
                if (before is not null && value?.Id != before.Id && !IsBusyApplying)
                {
                    Measurements = ItemMeasurements.None;
                }

                RaisePropertyChanged(nameof(PurchasingText));
                RaisePropertyChanged(nameof(IssuingText));
                RaisePropertyChanged(nameof(IsKeptByWeight));
            }
        }
    }

    private UnitOfMeasureDetail? _purchasingUnit;

    public UnitOfMeasureDetail? PurchasingUnit
    {
        get => _purchasingUnit;
        set
        {
            if (RaiseAndSetIfChanged(ref _purchasingUnit, value))
            {
                RaisePropertyChanged(nameof(PurchasingText));
            }
        }
    }

    private decimal? _purchasingFactor;

    public decimal? PurchasingFactor
    {
        get => _purchasingFactor;
        set
        {
            if (RaiseAndSetIfChanged(ref _purchasingFactor, value))
            {
                RaisePropertyChanged(nameof(PurchasingText));
            }
        }
    }

    private UnitOfMeasureDetail? _issuingUnit;

    public UnitOfMeasureDetail? IssuingUnit
    {
        get => _issuingUnit;
        set
        {
            if (RaiseAndSetIfChanged(ref _issuingUnit, value))
            {
                RaisePropertyChanged(nameof(IssuingText));
            }
        }
    }

    private decimal? _issuingFactor;

    public decimal? IssuingFactor
    {
        get => _issuingFactor;
        set
        {
            if (RaiseAndSetIfChanged(ref _issuingFactor, value))
            {
                RaisePropertyChanged(nameof(IssuingText));
            }
        }
    }

    private decimal? _reorderPoint;

    public decimal? ReorderPoint { get => _reorderPoint; set => RaiseAndSetIfChanged(ref _reorderPoint, value); }

    private decimal? _reorderQuantity;

    public decimal? ReorderQuantity { get => _reorderQuantity; set => RaiseAndSetIfChanged(ref _reorderQuantity, value); }

    private Choice? _preferredSupplier;

    public Choice? PreferredSupplier { get => _preferredSupplier; set => RaiseAndSetIfChanged(ref _preferredSupplier, value); }

    private LocationDetail? _defaultLocation;

    public LocationDetail? DefaultLocation { get => _defaultLocation; set => RaiseAndSetIfChanged(ref _defaultLocation, value); }

    private string _defaultSublocation = string.Empty;

    public string DefaultSublocation { get => _defaultSublocation; set => RaiseAndSetIfChanged(ref _defaultSublocation, value ?? string.Empty); }

    private bool _tracksExpiry;

    public bool TracksExpiry { get => _tracksExpiry; set => RaiseAndSetIfChanged(ref _tracksExpiry, value); }

    private decimal? _shelfLifeDays;

    public decimal? ShelfLifeDays { get => _shelfLifeDays; set => RaiseAndSetIfChanged(ref _shelfLifeDays, value); }

    private ItemMeasurements _measurements = ItemMeasurements.None;

    /// <summary>What one of its standard unit weighs and measures (docs/adr/0040), as typed.</summary>
    public ItemMeasurements Measurements { get => _measurements; set => RaiseAndSetIfChanged(ref _measurements, value); }

    /// <summary>Whether its standard unit is a weight itself, so there's no net weight to type.</summary>
    public bool IsKeptByWeight => StandardUnit is { } unit && (MeasurementRules.IsWeight(unit.Abbreviation) || MeasurementRules.IsWeight(unit.Name));

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    private bool _isActive = true;

    public bool IsActive { get => _isActive; set => RaiseAndSetIfChanged(ref _isActive, value); }

    /// <summary>The suppliers who sell it, typed straight into.</summary>
    public ObservableCollection<CatalogRow> Suppliers { get; } = [];

    public Func<CatalogRow> NewSupplierRow { get; }

    private CatalogRow? _selectedSupplier;

    public CatalogRow? SelectedSupplier { get => _selectedSupplier; set => RaiseAndSetIfChanged(ref _selectedSupplier, value); }

    private int _selectedDetailsTab;

    private ItemStock _itemStock = new([], 0m);

    /// <summary>The item's lots with stock, by place, as last read: the Stock tab's.</summary>
    public ItemStock ItemStock { get => _itemStock; private set => RaiseAndSetIfChanged(ref _itemStock, value); }

    private IReadOnlyList<StockCardLine> _stockCard = [];

    /// <summary>The item's movements with the running balance, as last read: the Stock Card tab's.</summary>
    public IReadOnlyList<StockCardLine> StockCard { get => _stockCard; private set => RaiseAndSetIfChanged(ref _stockCard, value); }

    /// <summary>The standard unit's abbreviation, as the stock tabs show quantities in.</summary>
    public string StockUnit => _saved is { } saved ? Choices.Units.FirstOrDefault(u => u.Id == saved.StandardUnitId)?.Abbreviation ?? string.Empty : string.Empty;

    /// <summary>The tab showing along the bottom: Details, Suppliers, Stock, then Stock Card.</summary>
    public int SelectedDetailsTab { get => _selectedDetailsTab; set => RaiseAndSetIfChanged(ref _selectedDetailsTab, value); }

    /// <summary>What one purchasing unit is worth, in words: "sack (= 25 kg)".</summary>
    public string? PurchasingText => Worth(PurchasingUnit, PurchasingFactor);

    public string? IssuingText => Worth(IssuingUnit, IssuingFactor);

    /// <summary>Who it last came from, as receiving set it.</summary>
    public string? LastSupplier => _saved?.LastSupplierId is { } id ? Choices.Suppliers.FirstOrDefault(s => s.Id == id)?.Name : null;

    public string? LastSavedText => _saved?.UpdatedAt?.ToString("MMM d, yyyy h:mm tt", System.Globalization.CultureInfo.CurrentCulture);

    private string? Worth(UnitOfMeasureDetail? unit, decimal? factor) =>
        unit is null || StandardUnit is null || factor is not > 0m ? null : UnitConversionRules.Describe(unit.Abbreviation, factor.Value, StandardUnit.Abbreviation);

    /// <summary>The user picks <paramref name="item"/> (a row, Open): read into the form, unless it's the one showing.</summary>
    public void Pick(ItemSummary item)
    {
        if (item.Id != SelectedItem?.Id || EditingId != item.Id)
        {
            SelectedItem = item;
            AreDetailsReady = false;
            _picks.OnNext(item);
        }
    }

    private async Task LoadDetailsAsync(ItemSummary? item, CancellationToken cancellationToken)
    {
        if (item is null)
        {
            return;
        }

        var detail = await _queries.GetAsync(item.Id, cancellationToken);
        var stock = await _stock.GetItemStockAsync(item.Id, cancellationToken);
        var card = await _stock.GetStockCardAsync(item.Id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        LoadIntoForm(detail);
        (ItemStock, StockCard) = (stock, card);
    }

    // The stock tabs follow every load: a receipt or a release on any PC moves them.
    private async Task ReadStockAsync()
    {
        if (EditingId != 0)
        {
            ItemStock = await _stock.GetItemStockAsync(EditingId, CancellationToken.None);
            StockCard = await _stock.GetStockCardAsync(EditingId, CancellationToken.None);
        }
        else
        {
            (ItemStock, StockCard) = (new ItemStock([], 0m), []);
        }
    }

    /// <summary>The saved item read into the form, as it's saved: its history starts again from it.</summary>
    private void LoadIntoForm(ItemDetail detail)
    {
        if (detail.Id != EditingId)
        {
            FormVersion++;
        }

        _saved = detail;
        ApplyRestore(() =>
        {
            EditingId = detail.Id;
            SavedVersion = detail.UpdatedAt;
            Show(ToSnapshot(detail));
            NextCode = string.Empty;
        });
        AreDetailsReady = true;
        History.Clear();
        History.MarkClean();
        RaisePropertyChanged(nameof(LastSupplier));
        RaisePropertyChanged(nameof(LastSavedText));
        RaisePropertyChanged(nameof(StockUnit));
    }

    /// <summary>New, in this form: a blank item in <paramref name="categoryId"/>, in the view's first unit.</summary>
    internal void StartNew(int? categoryId)
    {
        ForgetRecordToOpen();
        ClearForm(categoryId);
    }

    /// <summary>Copy: a new item like <paramref name="item"/>, named "… Copy", with no code: it's for saving, so it's unsaved.</summary>
    internal void StartCopyOf(ItemSummary item)
    {
        StartNew(item.CategoryId);
        _ = RunSafelyAsync(async () =>
        {
            var detail = await _queries.GetAsync(item.Id, CancellationToken.None);
            Show(ToSnapshot(detail) with { EditingId = 0, Code = string.Empty, Name = CopyNameFor(detail.Name) });
            await ShowNextCodeAsync();
        });
    }

    private string CopyNameFor(string name)
    {
        var copy = $"{name} Copy";
        for (var n = 2; _view.Items.Any(i => string.Equals(i.Name, copy, StringComparison.OrdinalIgnoreCase)); n++)
        {
            copy = $"{name} Copy {n}";
        }

        return copy;
    }

    private void ClearForm(int? categoryId)
    {
        if (_view.Form == this)
        {
            _view.List.EndNewRow();
        }

        History.Clear();
        FormVersion++;
        _saved = null;
        ApplyRestore(() =>
        {
            EditingId = 0;
            SavedVersion = null;
            SelectedItem = null;
            Show(new ItemFormSnapshot(
                0, string.Empty, string.Empty, string.Empty, categoryId, null, null, null, null, null, null, null, null, null, string.Empty, false, null,
                string.Empty, true, ItemMeasurements.None, []));
        });
        AreDetailsReady = true;
        History.MarkClean();
        RaisePropertyChanged(nameof(LastSupplier));
        RaisePropertyChanged(nameof(LastSavedText));
        (ItemStock, StockCard) = (new ItemStock([], 0m), []);
        _ = RunSafelyAsync(ShowNextCodeAsync);
    }

    private async Task ShowNextCodeAsync() =>
        NextCode = EditingId == 0 && Category is { } category ? (await _queries.NextCodeAsync(category.Id, CancellationToken.None)).Text : string.Empty;

    private static ItemFormSnapshot ToSnapshot(ItemDetail d) => new(
        d.Id, d.Code, d.Name, d.Description ?? string.Empty, d.CategoryId, d.StandardUnitId, d.PurchasingUnitId, d.PurchasingFactor, d.IssuingUnitId, d.IssuingFactor,
        d.ReorderPoint, d.ReorderQuantity, d.PreferredSupplierId, d.DefaultLocationId, d.DefaultSublocation, d.TracksExpiry, d.ShelfLifeDays, d.Remarks ?? string.Empty,
        d.IsActive, d.Measurements ?? ItemMeasurements.None, [.. d.Suppliers.Select(s => new CatalogRowSnapshot(s.SupplierId, s.SupplierCode ?? string.Empty, s.PackUnitId, s.PackFactor, s.LastPrice, s.LeadTimeDays))]);

    // Every field as the snapshot has it, its picks found in the view's lists by id.
    private void Show(ItemFormSnapshot s)
    {
        EditingId = s.EditingId;
        Code = s.Code;
        Name = s.Name;
        Description = s.Description;
        _category = Choices.Categories.FirstOrDefault(c => c.Id == s.CategoryId);
        RaisePropertyChanged(nameof(Category));
        StandardUnit = UnitOf(s.StandardUnitId);
        PurchasingUnit = UnitOf(s.PurchasingUnitId);
        PurchasingFactor = s.PurchasingFactor;
        IssuingUnit = UnitOf(s.IssuingUnitId);
        IssuingFactor = s.IssuingFactor;
        ReorderPoint = s.ReorderPoint;
        ReorderQuantity = s.ReorderQuantity;
        PreferredSupplier = Choices.Suppliers.FirstOrDefault(c => c.Id == s.PreferredSupplierId);
        DefaultLocation = Choices.Locations.FirstOrDefault(l => l.Id == s.DefaultLocationId);
        DefaultSublocation = s.DefaultSublocation;
        TracksExpiry = s.TracksExpiry;
        ShelfLifeDays = s.ShelfLifeDays;
        Measurements = s.Measurements;
        Remarks = s.Remarks;
        IsActive = s.IsActive;
        StandardUnitConversion = s.StandardUnitConversion;
        Suppliers.Clear();
        foreach (var row in s.Suppliers)
        {
            Suppliers.Add(Watched(new CatalogRow
            {
                Supplier = Choices.Suppliers.FirstOrDefault(c => c.Id == row.SupplierId),
                SupplierCode = row.SupplierCode,
                PackUnit = UnitOf(row.PackUnitId),
                PackFactor = row.PackFactor,
                LastPrice = row.LastPrice,
                LeadTimeDays = row.LeadTimeDays,
            }));
        }

        SelectedSupplier = null;
    }

    private CatalogRow Watched(CatalogRow row)
    {
        row.PropertyChanged += (_, _) => History.RefreshDirty();
        return row;
    }

    private UnitOfMeasureDetail? UnitOf(int? id) => id is null ? null : Choices.Units.FirstOrDefault(u => u.Id == id);

    /// <summary>The form as an undo step would hold it now.</summary>
    public ItemFormSnapshot Snapshot() => CaptureSnapshot();

    protected override ItemFormSnapshot CaptureSnapshot() => new(
        EditingId, Code, Name, Description, Category?.Id, StandardUnit?.Id, PurchasingUnit?.Id, PurchasingFactor, IssuingUnit?.Id, IssuingFactor,
        ReorderPoint, ReorderQuantity, PreferredSupplier?.Id, DefaultLocation?.Id, DefaultSublocation, TracksExpiry, ShelfLifeDays, Remarks, IsActive, Measurements,
        [.. Suppliers.Where(r => !r.IsBlank).Select(r => new CatalogRowSnapshot(r.Supplier?.Id, r.SupplierCode, r.PackUnit?.Id, r.PackFactor, r.LastPrice, r.LeadTimeDays))],
        StandardUnitConversion);

    protected override void RestoreSnapshot(ItemFormSnapshot snapshot, ItemFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        ApplyRestore(() => Show(snapshot));
    }

    protected override bool CanRecordUndo => AreDetailsReady && !IsBusyApplying;

    protected override string UnsavedChangesName => !string.IsNullOrWhiteSpace(Name) ? Name.Trim() : SelectedItem?.Name ?? "the new item";

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override async Task RevertToSavedAsync()
    {
        if (SelectedItem is { } item && EditingId == item.Id)
        {
            LoadIntoForm(await _queries.GetAsync(item.Id, CancellationToken.None));
        }
        else
        {
            ClearForm(Category?.Id);
        }
    }

    private ItemDetail ToDetail()
    {
        var s = CaptureSnapshot();
        return new(
            s.EditingId, s.Code.Trim(), s.Name.Trim(), Kept(s.Description), s.CategoryId, s.StandardUnitId ?? 0,
            s.PurchasingUnitId, s.PurchasingUnitId is null ? null : s.PurchasingFactor, s.IssuingUnitId, s.IssuingUnitId is null ? null : s.IssuingFactor,
            s.ReorderPoint, s.ReorderQuantity, s.PreferredSupplierId, _saved?.LastSupplierId, s.DefaultLocationId, s.DefaultLocationId is null ? string.Empty : s.DefaultSublocation.Trim(),
            s.TracksExpiry, s.ShelfLifeDays is { } days ? CatalogRow.Whole(days) : null, Kept(s.Remarks), s.IsActive, _saved?.RmsMaterialId, _saved?.UpdatedAt,
            [.. Suppliers.Where(r => !r.IsBlank).Select(r => r.ToEntry())], s.Measurements);
    }

    private static string? Kept(string typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();

    private async Task SaveAsync()
    {
        if (!AreDetailsReady)
        {
            return;
        }

        var id = await _editor.SaveAsync(new ItemSaveRequest(ToDetail(), SavedVersionToSend, ConversionToSend), CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        var detail = await _queries.GetAsync(id, CancellationToken.None);
        SelectedItem = _view.Items.FirstOrDefault(i => i.Id == id);
        LoadIntoForm(detail);
        await ReadStockAsync();
        SuccessMessage = $"{detail.Name} is saved.";
    }

    /// <summary>What the form shows, by id, as the view's load merges in, and whether the item was saved since with nothing typed.</summary>
    internal sealed class Load
    {
        public int? SelectedId { get; init; }

        public bool SavedSince { get; set; }
    }

    internal Load BeginLoad() => new() { SelectedId = SelectedItem?.Id };

    /// <summary>
    /// The view's load merges into the form, its lists merged already: the picks pointed at their fresh copies, what's typed
    /// left as it is. Run within the form's refresh, so nothing written is taken for the user's.
    /// </summary>
    internal void TakeLoad(Load load)
    {
        _selectedItem = _view.Items.FirstOrDefault(i => i.Id == load.SelectedId);
        RaisePropertyChanged(nameof(SelectedItem));
        _category = Category is { } c ? Choices.Categories.FirstOrDefault(x => x.Id == c.Id) : null;
        RaisePropertyChanged(nameof(Category));
        StandardUnit = UnitOf(StandardUnit?.Id);
        PurchasingUnit = UnitOf(PurchasingUnit?.Id);
        IssuingUnit = UnitOf(IssuingUnit?.Id);
        PreferredSupplier = PreferredSupplier is { } p ? Choices.Suppliers.FirstOrDefault(x => x.Id == p.Id) : null;
        DefaultLocation = DefaultLocation is { } l ? Choices.Locations.FirstOrDefault(x => x.Id == l.Id) : null;
        foreach (var row in Suppliers)
        {
            row.Supplier = row.Supplier is { } s ? Choices.Suppliers.FirstOrDefault(x => x.Id == s.Id) : null;
            row.PackUnit = UnitOf(row.PackUnit?.Id);
        }

        load.SavedSince = SelectedItem is { } showing && showing.Id == EditingId && FollowSavedVersion(showing.UpdatedAt);
        RaisePropertyChanged(nameof(LastSupplier));
    }

    internal async Task EndLoadAsync(Load load)
    {
        if (load.SavedSince && SelectedItem is { } item)
        {
            LoadIntoForm(await _queries.GetAsync(item.Id, CancellationToken.None));
        }

        await ReadStockAsync();
        OpenRecordAskedFor();
    }

    protected override int? FindRecordByName(string text) => RecordNameMatch.Best(_view.Items, i => i.Name, text)?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedItem?.Id;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.Items.FirstOrDefault(i => i.Id == id) is not { } item)
        {
            return false;
        }

        if (!_view.List.VisibleItems.Contains(item))
        {
            _view.List.SearchText = string.Empty;
        }

        Pick(item);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    /// <summary>The name typed into the new item's row goes into the form, as typed there: one undo step.</summary>
    internal void NameNew(string name) => AsUndoStep(() => Name = name);

    internal void ClearNewName() => Name = string.Empty;

    /// <summary>The item showing was renamed in the list, saved: the form and its undo steps take the name as given.</summary>
    internal void TakeRename(string name)
    {
        Name = name;
        History.RewriteAll(s => s with { Name = name });
    }

    /// <summary>The item showing was moved in the list, saved: the form and its undo steps take the category as given.</summary>
    internal void TakeMove(int? categoryId)
    {
        _category = Choices.Categories.FirstOrDefault(c => c.Id == categoryId);
        RaisePropertyChanged(nameof(Category));
        History.RewriteAll(s => s with { CategoryId = categoryId });
    }

    /// <summary>A category was deleted: no undo step puts it back.</summary>
    internal void ForgetCategory(int categoryId) => History.RewriteAll(s => s.CategoryId == categoryId ? s with { CategoryId = null } : s);

    public void Dispose() => _picks.Dispose();
}
