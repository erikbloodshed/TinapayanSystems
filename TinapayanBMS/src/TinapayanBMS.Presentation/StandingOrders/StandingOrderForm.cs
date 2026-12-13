using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Presentation.Orders;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.StandingOrders;

/// <summary>A standing order's form as it stands: what an undo step puts back, and what Save compares.</summary>
public sealed record StandingOrderFormSnapshot(
    int EditingId,
    int? StoreId,
    string Name,
    OrderDays Days,
    DateOnly StartDate,
    DateOnly? EndDate,
    TimeOnly? NeededAt,
    Fulfillment Fulfillment,
    bool IsActive,
    string Notes,
    ImmutableArray<OrderLineSnapshot> Lines) : IFormSnapshot<StandingOrderFormSnapshot>
{
    public bool ShowsSameAs(StandingOrderFormSnapshot other) =>
        this with { Lines = [] } == other with { Lines = [] } && Lines.SequenceEqual(other.Lines);
}

/// <summary>
/// One tab of the Standing Orders view: a store's regular replenishment, on the same days each week, as TinapayanSOC's
/// standing orders were: its store, days, first and last day, time, pickup or delivery, and products. Generate (the
/// view's) makes a received order from it for each of its days, which goes through the checks as any order does. A Save
/// is refused over a save made since the form opened it (its xmin).
/// </summary>
public sealed class StandingOrderForm : RecordScreenState<StandingOrderFormSnapshot>, IDisposable, IRecordScreen, ITabForm
{
    public const string NewTitle = "New standing order";

    private readonly StandingOrdersState _view;
    private readonly IStandingOrderRepository _standings;

    internal StandingOrderForm(StandingOrdersState view, IStandingOrderRepository standings, ILogger logger)
        : base(logger)
    {
        _view = view;
        _standings = standings;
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
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(SelectedRow!, this), () => SelectedRow is not null);
        AddLineCommand = new ScreenCommand(() => RunSafelyAsync(AddLine), () => ProductToAdd is not null && QuantityToAdd > 0m);
        RemoveLineCommand = new ScreenCommand(() => RunSafelyAsync(() => AsUndoStep(() => Lines.Remove(SelectedLine!))), () => SelectedLine is not null);
        ClearForm();
    }

    public StandingOrdersState View => _view;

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

    public int RecordId => SelectedRow?.Id ?? EditingId;

    public string TabTitle => HeaderTitle;

    private StandingOrder? _selectedRow;

    public StandingOrder? SelectedRow
    {
        get => _selectedRow;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selectedRow, value))
            {
                RaisePropertyChanged(nameof(RecordId));
                _view.FormShowsAnother(this, value is not null);
            }
        }
    }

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

    private int? _storeId;

    public int? StoreId
    {
        get => _storeId;
        set => RaiseAndSetIfChanged(ref _storeId, value);
    }

    private string _name = string.Empty;

    public string Name
    {
        get => _name;
        set => RaiseAndSetIfChanged(ref _name, value ?? string.Empty);
    }

    private OrderDays _days;

    /// <summary>The days of the week it's for.</summary>
    public OrderDays Days
    {
        get => _days;
        set => RaiseAndSetIfChanged(ref _days, value);
    }

    private DateOnly _startDate;

    public DateOnly StartDate
    {
        get => _startDate;
        set => RaiseAndSetIfChanged(ref _startDate, value);
    }

    private DateOnly? _endDate;

    /// <summary>Its last day; empty while it goes on.</summary>
    public DateOnly? EndDate
    {
        get => _endDate;
        set => RaiseAndSetIfChanged(ref _endDate, value);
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

    private bool _isActive = true;

    /// <summary>Generate makes orders from it only while it's active.</summary>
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

    public ObservableCollection<OrderLineRow> Lines { get; } = [];

    private OrderLineRow? _selectedLine;

    public OrderLineRow? SelectedLine
    {
        get => _selectedLine;
        set => RaiseAndSetIfChanged(ref _selectedLine, value);
    }

    private RmsProduct? _productToAdd;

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

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand AddLineCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    /// <summary>Whether <paramref name="day"/> is one of its days.</summary>
    public bool IsOn(DayOfWeek day) => StandingOrderRules.Includes(Days, day);

    /// <summary>A day's box ticked or cleared: one undo step.</summary>
    public void SetDay(DayOfWeek day, bool on) =>
        AsUndoStep(() => Days = on ? Days | StandingOrderRules.DayOf(day) : Days & ~StandingOrderRules.DayOf(day));

    public void Pick(StandingOrder? standing)
    {
        if (standing?.Id != SelectedRow?.Id || standing is null)
        {
            SelectedRow = standing;
            LoadIntoForm(standing);
        }
    }

    internal void StartNew()
    {
        ForgetRecordToOpen();
        ClearForm();
    }

    internal sealed class Load
    {
        public int? SelectedId { get; init; }

        public bool SavedSince { get; set; }
    }

    internal Load BeginLoad() => new() { SelectedId = SelectedRow?.Id };

    internal void TakeLoad(Load load)
    {
        SelectedRow = _view.List.Rows.FirstOrDefault(s => s.Id == load.SelectedId);
        load.SavedSince = FollowSavedVersion(SelectedRow is { } showing && showing.Id == EditingId ? showing.Version : SavedVersion);
    }

    internal void EndLoad(Load load)
    {
        if (load.SavedSince && SelectedRow is { } savedAgain)
        {
            LoadIntoForm(savedAgain);
        }

        OpenRecordAskedFor();
    }

    private void AddLine()
    {
        if (ProductToAdd is not { } product || QuantityToAdd <= 0m)
        {
            return;
        }

        var quantity = QuantityToAdd;
        AsUndoStep(() =>
        {
            if (Lines.FirstOrDefault(l => l.ProductId == product.Id) is { } line)
            {
                line.Quantity += quantity;
            }
            else
            {
                Lines.Add(new OrderLineRow(product.Id, product.Name, quantity, History.RefreshDirty));
            }
        });
        History.RefreshDirty();
        ProductToAdd = null;
        QuantityToAdd = 1m;
    }

    private async Task SaveAsync()
    {
        var sortOrder = 0;
        var standing = new StandingOrder
        {
            Id = EditingId,
            StoreId = StoreId ?? 0,
            Name = Name,
            Days = Days,
            StartDate = StartDate,
            EndDate = EndDate,
            NeededAt = NeededAt,
            Fulfillment = Fulfillment,
            IsActive = IsActive,
            Notes = Notes,
            Lines = [.. Lines.Select(l => new StandingOrderLine { SortOrder = ++sortOrder, ProductId = l.ProductId, ProductName = l.ProductName, Quantity = l.Quantity })],
            Version = SavedVersionToSend ?? 0,
        };
        var id = await _standings.SaveAsync(standing, CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        var saved = _view.List.Rows.FirstOrDefault(s => s.Id == id);
        SelectedRow = saved;
        LoadIntoForm(saved);
        SuccessMessage = $"{standing.Name} was saved.";
    }

    private void ClearForm()
    {
        History.Clear();
        SelectedRow = null;
        FormVersion++;
        EditingId = 0;
        SavedVersion = null;
        HeaderTitle = NewTitle;
        Fill(new StandingOrder { StoreId = _view.DefaultStoreId ?? 0, StartDate = _view.Today, IsActive = true });
        History.MarkClean();
    }

    private void LoadIntoForm(StandingOrder? standing)
    {
        if (standing is null)
        {
            ClearForm();
            return;
        }

        History.Clear();
        if (standing.Id != EditingId)
        {
            FormVersion++;
        }

        EditingId = standing.Id;
        SavedVersion = standing.Version;
        HeaderTitle = standing.Name;
        Fill(standing);
        History.MarkClean();
    }

    private void Fill(StandingOrder standing)
    {
        StoreId = standing.StoreId == 0 ? null : standing.StoreId;
        Name = standing.Name;
        Days = standing.Days;
        StartDate = standing.StartDate;
        EndDate = standing.EndDate;
        NeededAt = standing.NeededAt;
        Fulfillment = standing.Fulfillment;
        IsActive = standing.IsActive;
        Notes = standing.Notes ?? string.Empty;
        ReplaceLines(standing.Lines.OrderBy(l => l.SortOrder).Select(l => new OrderLineSnapshot(l.ProductId, l.ProductName, l.Quantity)));
    }

    private void ReplaceLines(IEnumerable<OrderLineSnapshot> lines)
    {
        Lines.Clear();
        foreach (var line in lines)
        {
            Lines.Add(new OrderLineRow(line.ProductId, line.ProductName, line.Quantity, History.RefreshDirty));
        }

        SelectedLine = null;
    }

    protected override StandingOrderFormSnapshot CaptureSnapshot() => new(
        EditingId, StoreId, Name, Days, StartDate, EndDate, NeededAt, Fulfillment, IsActive, Notes,
        [.. Lines.Select(l => new OrderLineSnapshot(l.ProductId, l.ProductName, l.Quantity))]);

    protected override void RestoreSnapshot(StandingOrderFormSnapshot snapshot, StandingOrderFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        StoreId = snapshot.StoreId;
        Name = snapshot.Name;
        Days = snapshot.Days;
        StartDate = snapshot.StartDate;
        EndDate = snapshot.EndDate;
        NeededAt = snapshot.NeededAt;
        Fulfillment = snapshot.Fulfillment;
        IsActive = snapshot.IsActive;
        Notes = snapshot.Notes;
        ReplaceLines(snapshot.Lines);
    }

    protected override string UnsavedChangesName => Name.Trim().Length == 0 ? "the new standing order" : Name.Trim();

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override Task RevertToSavedAsync()
    {
        LoadIntoForm(SelectedRow);
        return Task.CompletedTask;
    }

    protected override int? FindRecordByName(string text) => RecordNameMatch.Best(_view.List.Rows, s => s.Name, text)?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedRow?.Id;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.List.Rows.FirstOrDefault(s => s.Id == id) is not { } standing)
        {
            return false;
        }

        Pick(standing);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose()
    {
    }
}
