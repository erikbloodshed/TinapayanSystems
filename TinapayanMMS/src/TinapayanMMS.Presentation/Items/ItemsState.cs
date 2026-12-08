using System.Collections.ObjectModel;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Items;

/// <summary>An item listed under its category, as the Items screen's list shows it.</summary>
public sealed record ItemGroup(string Category, IReadOnlyList<ItemSummary> Items);

/// <summary>
/// The Items screen (docs/adr/0021): the items down the left by category, filtered as it's typed into, the one picked in
/// a form beside them with its units, reorder figures, default place, expiry and suppliers. Another PC's save shows in
/// the list at once, and in the form only while nothing is typed there (docs/adr/0012).
/// </summary>
public sealed class ItemsState : ScreenState
{
    public const string NoCategory = "No category";

    private readonly IItemQueries _queries;
    private readonly IItemEditor _editor;

    public ItemsState(IItemQueries queries, IItemEditor editor, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        NewCommand = new ScreenCommand(() => RunSafelyAsync(StartNewAsync));
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => HasEdits);
        RemoveSupplierCommand = ScreenCommand.Of(() => Suppliers.Remove(SelectedSupplier!), () => SelectedSupplier is not null);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand NewCommand { get; }

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand RemoveSupplierCommand { get; }

    private IReadOnlyList<ItemSummary> _items = [];

    public IReadOnlyList<ItemSummary> Items
    {
        get => _items;
        private set => RaiseAndSetIfChanged(ref _items, value);
    }

    private ItemChoices _choices = new([], [], [], []);

    public ItemChoices Choices
    {
        get => _choices;
        private set => RaiseAndSetIfChanged(ref _choices, value);
    }

    private string _filter = string.Empty;

    /// <summary>What the list is filtered by: part of a code or a name.</summary>
    public string Filter
    {
        get => _filter;
        set => RaiseAndSetIfChanged(ref _filter, value ?? string.Empty);
    }

    private bool _showInactive;

    public bool ShowInactive
    {
        get => _showInactive;
        set => RaiseAndSetIfChanged(ref _showInactive, value);
    }

    /// <summary>The items listed, under their categories in name order, those with none last.</summary>
    public IReadOnlyList<ItemGroup> Groups
    {
        get
        {
            var names = Choices.Categories.ToDictionary(c => c.Id, c => c.Name);
            var filter = Filter.Trim();
            return [.. Items
                .Where(i => (ShowInactive || i.IsActive || i.Id == Picked?.Id)
                    && (filter.Length == 0 || i.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase) || i.Code.Contains(filter, StringComparison.CurrentCultureIgnoreCase)))
                .GroupBy(i => i.CategoryId is { } id && names.TryGetValue(id, out var name) ? name : NoCategory)
                .OrderBy(g => g.Key == NoCategory).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
                .Select(g => new ItemGroup(g.Key, [.. g.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)]))];
        }
    }

    private ItemDetail? _picked;

    /// <summary>The item in the form as last read; null for a new one.</summary>
    public ItemDetail? Picked
    {
        get => _picked;
        private set => RaiseAndSetIfChanged(ref _picked, value);
    }

    private bool _isOpen;

    /// <summary>Whether the form shows an item, picked or new.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        private set => RaiseAndSetIfChanged(ref _isOpen, value);
    }

    private string _code = string.Empty;

    public string Code { get => _code; set => RaiseAndSetIfChanged(ref _code, value ?? string.Empty); }

    private string _nextCode = string.Empty;

    /// <summary>The code a new item takes from its category when Code is left empty.</summary>
    public string NextCode { get => _nextCode; private set => RaiseAndSetIfChanged(ref _nextCode, value); }

    private string _name = string.Empty;

    public string Name { get => _name; set => RaiseAndSetIfChanged(ref _name, value ?? string.Empty); }

    private string _description = string.Empty;

    public string Description { get => _description; set => RaiseAndSetIfChanged(ref _description, value ?? string.Empty); }

    private Choice? _category;

    public Choice? Category
    {
        get => _category;
        set
        {
            if (RaiseAndSetIfChanged(ref _category, value) && Picked is null)
            {
                _ = RunSafelyAsync(ShowNextCodeAsync);
            }
        }
    }

    private UnitOfMeasureDetail? _standardUnit;

    public UnitOfMeasureDetail? StandardUnit { get => _standardUnit; set => RaiseAndSetIfChanged(ref _standardUnit, value); }

    private UnitOfMeasureDetail? _purchasingUnit;

    public UnitOfMeasureDetail? PurchasingUnit { get => _purchasingUnit; set => RaiseAndSetIfChanged(ref _purchasingUnit, value); }

    private decimal? _purchasingFactor;

    public decimal? PurchasingFactor { get => _purchasingFactor; set => RaiseAndSetIfChanged(ref _purchasingFactor, value); }

    private UnitOfMeasureDetail? _issuingUnit;

    public UnitOfMeasureDetail? IssuingUnit { get => _issuingUnit; set => RaiseAndSetIfChanged(ref _issuingUnit, value); }

    private decimal? _issuingFactor;

    public decimal? IssuingFactor { get => _issuingFactor; set => RaiseAndSetIfChanged(ref _issuingFactor, value); }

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

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    private bool _isActive = true;

    public bool IsActive { get => _isActive; set => RaiseAndSetIfChanged(ref _isActive, value); }

    /// <summary>The suppliers who sell it, typed straight into.</summary>
    public ObservableCollection<CatalogRow> Suppliers { get; } = [];

    public Func<CatalogRow> NewSupplierRow { get; } = () => new CatalogRow();

    private CatalogRow? _selectedSupplier;

    public CatalogRow? SelectedSupplier { get => _selectedSupplier; set => RaiseAndSetIfChanged(ref _selectedSupplier, value); }

    /// <summary>The name the last supplier it came from goes by, as receiving set it.</summary>
    public string? LastSupplier => Picked?.LastSupplierId is { } id ? Choices.Suppliers.FirstOrDefault(s => s.Id == id)?.Name : null;

    /// <summary>What one purchasing unit is worth, in words: "sack (= 25 kg)".</summary>
    public string? PurchasingText => Worth(PurchasingUnit, PurchasingFactor);

    public string? IssuingText => Worth(IssuingUnit, IssuingFactor);

    public bool HasEdits => IsOpen && Typed(Picked?.Id ?? 0, Picked) is var typed && (Picked is { } picked ? !Same(typed, picked) : !Same(typed, Blank(typed.StandardUnitId)));

    public async Task PickAsync(int id)
    {
        await RunSafelyAsync(async () => Show(await _queries.GetAsync(id, CancellationToken.None)));
    }

    private string? Worth(UnitOfMeasureDetail? unit, decimal? factor) =>
        unit is null || StandardUnit is null || factor is not > 0m ? null : UnitConversionRules.Describe(unit.Abbreviation, factor.Value, StandardUnit.Abbreviation);

    private async Task LoadAsync()
    {
        Choices = await _queries.GetChoicesAsync(CancellationToken.None);
        Items = await _queries.ListAsync(CancellationToken.None);
        if (Picked is { } picked && !HasEdits)
        {
            if (Items.Any(i => i.Id == picked.Id))
            {
                Show(await _queries.GetAsync(picked.Id, CancellationToken.None));
            }
        }
        else if (Picked is null && IsOpen && !HasEdits)
        {
            Show(null);
        }
    }

    private async Task StartNewAsync()
    {
        Show(null);
        await Task.CompletedTask;
    }

    private async Task ShowNextCodeAsync() =>
        NextCode = Category is { } category ? (await _queries.NextCodeAsync(category.Id, CancellationToken.None)).Text : string.Empty;

    private void Show(ItemDetail? item)
    {
        var shown = item ?? Blank(0);
        Picked = item;
        IsOpen = true;
        Code = shown.Code;
        NextCode = string.Empty;
        Name = shown.Name;
        Description = shown.Description ?? string.Empty;
        _category = Choices.Categories.FirstOrDefault(c => c.Id == shown.CategoryId);
        RaisePropertyChanged(nameof(Category));
        StandardUnit = UnitOf(shown.StandardUnitId);
        PurchasingUnit = UnitOf(shown.PurchasingUnitId);
        PurchasingFactor = shown.PurchasingFactor;
        IssuingUnit = UnitOf(shown.IssuingUnitId);
        IssuingFactor = shown.IssuingFactor;
        ReorderPoint = shown.ReorderPoint;
        ReorderQuantity = shown.ReorderQuantity;
        PreferredSupplier = Choices.Suppliers.FirstOrDefault(s => s.Id == shown.PreferredSupplierId);
        DefaultLocation = Choices.Locations.FirstOrDefault(l => l.Id == shown.DefaultLocationId);
        DefaultSublocation = shown.DefaultSublocation;
        TracksExpiry = shown.TracksExpiry;
        ShelfLifeDays = shown.ShelfLifeDays;
        Remarks = shown.Remarks ?? string.Empty;
        IsActive = shown.IsActive;
        Suppliers.Clear();
        foreach (var entry in shown.Suppliers)
        {
            Suppliers.Add(new CatalogRow
            {
                Supplier = Choices.Suppliers.FirstOrDefault(s => s.Id == entry.SupplierId),
                SupplierCode = entry.SupplierCode ?? string.Empty,
                PackUnit = UnitOf(entry.PackUnitId),
                PackFactor = entry.PackFactor,
                LastPrice = entry.LastPrice,
                LeadTimeDays = entry.LeadTimeDays,
            });
        }

        SelectedSupplier = null;
        RaisePropertyChanged(nameof(LastSupplier));
    }

    private UnitOfMeasureDetail? UnitOf(int? id) => id is null ? null : Choices.Units.FirstOrDefault(u => u.Id == id);

    private static ItemDetail Blank(int standardUnitId) => new(
        0, string.Empty, string.Empty, null, null, standardUnitId, null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null, []);

    // The form as typed, each field as it's kept.
    private ItemDetail Typed(int id, ItemDetail? picked) => new(
        id, Code.Trim(), Name.Trim(), Kept(Description), Category?.Id, StandardUnit?.Id ?? 0,
        PurchasingUnit?.Id, PurchasingUnit is null ? null : PurchasingFactor, IssuingUnit?.Id, IssuingUnit is null ? null : IssuingFactor,
        ReorderPoint, ReorderQuantity, PreferredSupplier?.Id, picked?.LastSupplierId, DefaultLocation?.Id, DefaultLocation is null ? string.Empty : DefaultSublocation.Trim(),
        TracksExpiry, ShelfLifeDays is { } days ? CatalogRow.Whole(days) : null, Kept(Remarks), IsActive, picked?.RmsMaterialId, picked?.UpdatedAt,
        [.. Suppliers.Where(row => !row.IsBlank).Select(row => row.ToEntry())]);

    private static bool Same(ItemDetail a, ItemDetail b) => a with { Suppliers = [] } == b with { Suppliers = [] } && a.Suppliers.SequenceEqual(b.Suppliers);

    private static string? Kept(string typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();

    private async Task SaveAsync()
    {
        var picked = Picked;
        var id = await _editor.SaveAsync(
            new ItemSaveRequest(Typed(picked?.Id ?? 0, picked), picked is null ? null : SavedVersionRules.OpenedAs(picked.UpdatedAt)),
            CancellationToken.None);
        Items = await _queries.ListAsync(CancellationToken.None);
        Show(await _queries.GetAsync(id, CancellationToken.None));
        SuccessMessage = $"{Name} is saved.";
    }
}
