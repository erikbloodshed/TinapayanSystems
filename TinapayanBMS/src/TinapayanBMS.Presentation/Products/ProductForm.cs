using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Products;

/// <summary>A product's form as it stands: what an undo step puts back, and what Save compares.</summary>
public sealed record ProductFormSnapshot(
    int ProductId,
    int? MinimumNoticeHours,
    decimal? DailyCapacity,
    bool IsHighRisk,
    int? MaxHoursToCustomer,
    decimal? MaxPerDay,
    string ChillerSpace,
    string HoldingTemperature,
    string TransportNeeds,
    string StorageInstructions) : IFormSnapshot<ProductFormSnapshot>
{
    public bool ShowsSameAs(ProductFormSnapshot other) => this == other;
}

/// <summary>
/// One tab of the Products view: what Production asks of an order for one of TinapayanRMS's products (SOP-PRD-001, steps 2
/// and 3): the minimum notice, what the shop can make in a day, and whether it's on QA's High-Risk Product List, with QA's
/// limits and the storage and consume-by instruction the acceptance gives the customer. The product itself is RMS's, so
/// its name is only shown. As the Groups view's form: what it holds is in the list's row, so a pick fills it at once. A
/// Save is refused over a save made since the form opened the product's rule (its xmin), or a rule made since it opened a
/// product with none.
/// </summary>
public sealed class ProductForm : RecordScreenState<ProductFormSnapshot>, IDisposable, IRecordScreen, ITabForm
{
    private readonly ProductsState _view;
    private readonly IProductRuleRepository _rules;

    internal ProductForm(ProductsState view, IProductRuleRepository rules, ILogger logger)
        : base(logger)
    {
        _view = view;
        _rules = rules;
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
        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => History.IsDirty && SelectedRow is not null);
        DeleteCommand = new ScreenCommand(() => Task.CompletedTask, () => false);
    }

    public ProductsState View => _view;

    private int _editingId;

    /// <summary>The product the form holds, by RMS's id: 0 until one is picked.</summary>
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

    public int RecordId => SelectedRow?.Id ?? EditingId;

    public string TabTitle => HeaderTitle;

    private ProductRow? _selectedRow;

    /// <summary>The product the form is for, as the list has it.</summary>
    public ProductRow? SelectedRow
    {
        get => _selectedRow;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selectedRow, value))
            {
                RaisePropertyChanged(nameof(RecordId));
                RaisePropertyChanged(nameof(Caption));
                _view.FormShowsAnother(this, value is not null);
            }
        }
    }

    private string _headerTitle = "Products";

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

    /// <summary>"Breads · no rule yet: an order is checked only for being on the product list."</summary>
    public string Caption => SelectedRow is not { } row
        ? string.Empty
        : row.Rule is null
            ? $"{row.Category} · No rule yet: an order for it is checked only for being on the current product list."
            : row.Category;

    private int? _minimumNoticeHours;

    /// <summary>The fewest hours between an order reaching Production and its pickup or delivery; empty for none.</summary>
    public int? MinimumNoticeHours
    {
        get => _minimumNoticeHours;
        set => RaiseAndSetIfChanged(ref _minimumNoticeHours, value);
    }

    private decimal? _dailyCapacity;

    /// <summary>The most units the shop makes in a day, all orders together; empty for no limit.</summary>
    public decimal? DailyCapacity
    {
        get => _dailyCapacity;
        set => RaiseAndSetIfChanged(ref _dailyCapacity, value);
    }

    private bool _isHighRisk;

    /// <summary>On QA's High-Risk Product List: its limits show, and an order over its most a day goes to QA.</summary>
    public bool IsHighRisk
    {
        get => _isHighRisk;
        set => RaiseAndSetIfChanged(ref _isHighRisk, value);
    }

    private int? _maxHoursToCustomer;

    public int? MaxHoursToCustomer
    {
        get => _maxHoursToCustomer;
        set => RaiseAndSetIfChanged(ref _maxHoursToCustomer, value);
    }

    private decimal? _maxPerDay;

    public decimal? MaxPerDay
    {
        get => _maxPerDay;
        set => RaiseAndSetIfChanged(ref _maxPerDay, value);
    }

    private string _chillerSpace = string.Empty;

    public string ChillerSpace
    {
        get => _chillerSpace;
        set => RaiseAndSetIfChanged(ref _chillerSpace, value ?? string.Empty);
    }

    private string _holdingTemperature = string.Empty;

    public string HoldingTemperature
    {
        get => _holdingTemperature;
        set => RaiseAndSetIfChanged(ref _holdingTemperature, value ?? string.Empty);
    }

    private string _transportNeeds = string.Empty;

    public string TransportNeeds
    {
        get => _transportNeeds;
        set => RaiseAndSetIfChanged(ref _transportNeeds, value ?? string.Empty);
    }

    private string _storageInstructions = string.Empty;

    /// <summary>The storage and consume-by instruction for the customer, written on the acceptance.</summary>
    public string StorageInstructions
    {
        get => _storageInstructions;
        set => RaiseAndSetIfChanged(ref _storageInstructions, value ?? string.Empty);
    }

    public ScreenCommand LoadCommand => _view.LoadCommand;

    /// <summary>Never enabled: a product is added in RMS.</summary>
    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    /// <summary>Never enabled: a product is deleted in RMS, and a rule emptied is a rule with no limits.</summary>
    public ScreenCommand DeleteCommand { get; }

    /// <summary>The user picks <paramref name="product"/>: it fills the form, unless it's the one showing.</summary>
    public void Pick(ProductRow? product)
    {
        if (product?.Id != SelectedRow?.Id || product is null)
        {
            SelectedRow = product;
            LoadIntoForm(product);
        }
    }

    /// <summary>What the form was showing as the view's load set out.</summary>
    internal sealed class Load
    {
        public int? SelectedId { get; init; }

        public bool SavedSince { get; set; }
    }

    internal Load BeginLoad() => new() { SelectedId = SelectedRow?.Id };

    internal void TakeLoad(Load load)
    {
        SelectedRow = _view.List.Rows.FirstOrDefault(p => p.Id == load.SelectedId);
        if (SelectedRow is { } row)
        {
            HeaderTitle = row.Name;
            load.SavedSince = FollowSavedVersion(row.Rule?.Version);
        }
    }

    internal void EndLoad(Load load)
    {
        if (load.SavedSince && SelectedRow is { } savedAgain)
        {
            LoadIntoForm(savedAgain);
        }

        OpenRecordAskedFor();
    }

    private async Task SaveAsync()
    {
        var row = SelectedRow!;
        await _rules.SaveAsync(
            new ProductRule
            {
                RmsProductId = row.Id,
                CachedName = row.Name,
                MinimumNoticeHours = MinimumNoticeHours,
                DailyCapacity = DailyCapacity,
                IsHighRisk = IsHighRisk,
                MaxHoursToCustomer = MaxHoursToCustomer,
                MaxPerDay = MaxPerDay,
                ChillerSpace = ChillerSpace,
                HoldingTemperature = HoldingTemperature,
                TransportNeeds = TransportNeeds,
                StorageInstructions = StorageInstructions,
            },
            SavedVersion,
            CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        var saved = _view.List.Rows.FirstOrDefault(p => p.Id == row.Id);
        SelectedRow = saved;
        LoadIntoForm(saved);
        SuccessMessage = $"{row.Name}'s rule was saved.";
    }

    private void LoadIntoForm(ProductRow? product)
    {
        History.Clear();
        if ((product?.Id ?? 0) != EditingId)
        {
            FormVersion++;
        }

        var rule = product?.Rule;
        EditingId = product?.Id ?? 0;
        SavedVersion = rule?.Version;
        HeaderTitle = product?.Name ?? "Products";
        MinimumNoticeHours = rule?.MinimumNoticeHours;
        DailyCapacity = rule?.DailyCapacity;
        IsHighRisk = rule?.IsHighRisk ?? false;
        MaxHoursToCustomer = rule?.MaxHoursToCustomer;
        MaxPerDay = rule?.MaxPerDay;
        ChillerSpace = rule?.ChillerSpace ?? string.Empty;
        HoldingTemperature = rule?.HoldingTemperature ?? string.Empty;
        TransportNeeds = rule?.TransportNeeds ?? string.Empty;
        StorageInstructions = rule?.StorageInstructions ?? string.Empty;
        RaisePropertyChanged(nameof(Caption));
        History.MarkClean();
    }

    protected override ProductFormSnapshot CaptureSnapshot() => new(
        EditingId, MinimumNoticeHours, DailyCapacity, IsHighRisk, MaxHoursToCustomer, MaxPerDay,
        ChillerSpace, HoldingTemperature, TransportNeeds, StorageInstructions);

    protected override void RestoreSnapshot(ProductFormSnapshot snapshot, ProductFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        MinimumNoticeHours = snapshot.MinimumNoticeHours;
        DailyCapacity = snapshot.DailyCapacity;
        IsHighRisk = snapshot.IsHighRisk;
        MaxHoursToCustomer = snapshot.MaxHoursToCustomer;
        MaxPerDay = snapshot.MaxPerDay;
        ChillerSpace = snapshot.ChillerSpace;
        HoldingTemperature = snapshot.HoldingTemperature;
        TransportNeeds = snapshot.TransportNeeds;
        StorageInstructions = snapshot.StorageInstructions;
    }

    protected override string UnsavedChangesName => SelectedRow is { } row ? $"{row.Name}'s rule" : "the product's rule";

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override Task RevertToSavedAsync()
    {
        LoadIntoForm(SelectedRow);
        return Task.CompletedTask;
    }

    protected override int? FindRecordByName(string text) => RecordNameMatch.Best(_view.List.Rows, p => p.Name, text)?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedRow?.Id;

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
