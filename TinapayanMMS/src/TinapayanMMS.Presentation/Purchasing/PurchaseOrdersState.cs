using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>
/// The Purchase Orders view: the orders in a list by step beside a strip of tabs, each an order's form (PurchaseOrderForm),
/// a new one among the open ones as it's typed; and Reorder Stock (<see cref="Reorder"/>), which makes orders of what's due.
/// </summary>
public sealed class PurchaseOrdersState : RecordViewState<PurchaseOrderForm>, IFormsListHost
{
    public const string OpenFolder = "Open";
    public const string CompletedFolder = "Completed";
    public const string CancelledFolder = "Cancelled";

    private readonly IPurchaseOrderQueries _queries;
    private readonly IPurchaseOrderEditor _editor;
    private readonly IPurchaseOrderStockEditor _stock;
    private readonly IItemEditor _items;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public PurchaseOrdersState(
        IPurchaseOrderQueries queries, PurchaseOrderEditors editors, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(editors);
        _queries = queries;
        _editor = editors.Orders;
        _stock = editors.Stock;
        _items = editors.Items;
        _user = user;
        _clock = clock;
        _logger = logger;
        List = new FormsList(
            this,
            new FormTree([OpenFolder, CompletedFolder, CancelledFolder], new HashSet<string> { OpenFolder }),
            "New order",
            OpenFolder);
        Reorder = new ReorderState(queries, _editor, this, logger);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => List.NewInList());
    }

    public FormsList List { get; }

    public ReorderState Reorder { get; }

    public IReadOnlyList<PurchaseOrderSummary> Summaries { get; private set; } = [];

    public PurchasingChoices Choices { get; private set; } = PurchasingChoices.Empty;

    // What the item list tells of each item, by its id: looked up for every line of the list as it's drawn.
    internal IReadOnlyDictionary<int, ItemFigures> Figures { get; private set; } = new Dictionary<int, ItemFigures>();

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override PurchaseOrderForm NewForm() => new(this, _queries, _editor, _stock, _user, _logger);

    /// <summary>
    /// A step in words: "Open", "Partly received", or "All received" when <paramref name="allIn"/> says everything ordered
    /// has come and it isn't completed yet; received in full and completed short are both "Completed".
    /// </summary>
    public static string StepText(PurchaseOrderStatus status, bool allIn = false) => PurchaseOrderRules.Now(status) switch
    {
        PurchaseOrderStatus.Placed => "Open",
        PurchaseOrderStatus.PartlyReceived => allIn ? "All received" : "Partly received",
        PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort => "Completed",
        _ => PurchaseOrderRules.Now(status).ToString(),
    };

    // As the step reads now: one stored as a draft, submitted or approved before orders opened on their first save is open.
    private static string FolderOf(PurchaseOrderStatus status) => PurchaseOrderRules.Now(status) switch
    {
        PurchaseOrderStatus.Placed or PurchaseOrderStatus.PartlyReceived => OpenFolder,
        PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort => CompletedFolder,
        _ => CancelledFolder,
    };

    private static FormListEntry EntryOf(PurchaseOrderSummary o)
    {
        // The folder says the rest; an open order, or one completed short, says how much has come.
        var step = o.Status switch
        {
            PurchaseOrderStatus.PartlyReceived or PurchaseOrderStatus.ClosedShort => $" · {o.ReceivedPercent.ToString(CultureInfo.CurrentCulture)}% received",
            _ => null,
        };
        return new(
            o.Id,
            o.Number ?? "Draft",
            $"{o.OrderedOn.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)} · {o.Supplier}{step}",
            FolderOf(o.Status),
            $"{o.OrderedOn:yyyy-MM-dd}/{o.Number}/{o.Id:D9}",
            o.UpdatedAt,
            o.Number is null);
    }

    private async Task LoadAsync()
    {
        var choices = await _queries.GetChoicesAsync(CancellationToken.None);
        var summaries = await _queries.ListAsync(CancellationToken.None);
        var forms = Tabs.All.Select(tab => tab.Form).ToList();
        var loads = forms.Select(form => (Form: form, Load: form.BeginLoad())).ToList();
        RefreshingEach(forms, () =>
        {
            ApplyRefresh(() =>
            {
                Choices = choices;
                Figures = (choices.Figures ?? []).ToDictionary(f => f.ItemId);
                Summaries = summaries;
                Entries = [.. summaries.Select(EntryOf)];
                RaisePropertyChanged(nameof(Summaries));
                List.RefreshTree();
            });
            foreach (var (form, load) in loads)
            {
                form.TakeLoad(load);
            }
        });
        foreach (var (form, load) in loads)
        {
            await form.EndLoadAsync(load);
        }

        OpenRecordWaiting();
    }

    private void OpenFromList(int id, bool keep = false)
    {
        if (Summaries.FirstOrDefault(r => r.Id == id) is { } order)
        {
            OpenInTab(id, keep, form => form.Pick(order));
        }
    }

    public override void OpenRecord(int id)
    {
        RecordToOpen = null;
        if (Summaries.All(r => r.Id != id))
        {
            RecordToOpen = id;
            return;
        }

        if (List.VisibleEntries.All(e => e.Id != id))
        {
            List.SearchText = string.Empty;
        }

        OpenFromList(id);
    }

    public override bool OpenByName(string text)
    {
        if (Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } order)
        {
            return false;
        }

        OpenRecord(order.Id);
        return true;
    }

    // A numbered order is an administrator's to delete (docs/adr/0027): the question names it, and what goes with it.
    internal Task DeleteAsync(int id, PurchaseOrderForm? asker) =>
        DeleteRecordAsync(
            id,
            asker,
            asker is { EditingId: var editing, Number: { } number } && editing == id
                ? $"Delete {number}? It goes for good, with any lines typed on its Receive tab, and its number isn't used again. This can't be undone."
                : "Delete this purchase order? This can't be undone.",
            () => _editor.DeleteAsync(
                asker is { EditingId: var opened } && opened == id ? asker.DeleteStep : new PurchaseOrderStep(id, SavedVersionRules.OpenedAs(Summaries.FirstOrDefault(o => o.Id == id)?.UpdatedAt)),
                CancellationToken.None));

    /// <summary>
    /// Adds an item of that name kept in that unit (Items' Edit right), as a line's item list offers to, and reads the view
    /// again, so it lists it. The item as saved when that read fails: it's there, and the next read lists it.
    /// </summary>
    internal async Task<ReceivingItemChoice> AddItemAsync(NewOrderItem item)
    {
        var id = await _items.SaveAsync(
            new ItemSaveRequest(
                new ItemDetail(
                    0, item.Name, null, null, item.StandardUnitId, null, null, null, null, null, null, null, null, null, string.Empty, null, true, null, null, []),
                null),
            CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        return Choices.Items.FirstOrDefault(i => i.Id == id)
            ?? new ReceivingItemChoice(id, item.Name, true, null, string.Empty, item.StandardUnitId, null, null, null, null);
    }

    private PurchaseOrderFormSnapshot? _copying;

    /// <summary>Copy: a new order like <paramref name="copy"/>, in the list as New does.</summary>
    internal void StartCopyOf(PurchaseOrderFormSnapshot copy)
    {
        _copying = copy;
        try
        {
            List.NewInList();
        }
        finally
        {
            _copying = null;
        }
    }

    /// <summary>The orders Make Purchase Orders made, each opened in a tab of its own.</summary>
    internal async Task OpenMadeAsync(IReadOnlyList<int> ids)
    {
        await LoadCommand.ExecuteAsync();
        foreach (var id in ids)
        {
            OpenFromList(id, keep: true);
        }
    }

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

    void IFormsListHost.KeepOpen(int id) => OpenFromList(id, keep: true);

    void IFormsListHost.StartNew() => OpenDraft(form =>
    {
        if (_copying is { } copy)
        {
            form.StartCopyOf(copy);
        }
        else
        {
            form.StartNew();
        }
    });

    Task IFormsListHost.DeleteAsync(int id) => DeleteAsync(id, Form);
}

/// <summary>
/// What the Purchase Orders view saves through: the orders, what comes in on them, and the items a line's item list adds.
/// One thing the view takes, as ItemLookupEditors is.
/// </summary>
public sealed record PurchaseOrderEditors(IPurchaseOrderEditor Orders, IPurchaseOrderStockEditor Stock, IItemEditor Items);

/// <summary>An item to add from an order's line: its name, and the unit its stock is kept in; the Items screen has the rest.</summary>
public sealed record NewOrderItem(string Name, int StandardUnitId);

/// <summary>
/// Reorder Stock: the items at or below their reorder point, counting what's on order, each with a suggestion in its
/// purchasing unit from its preferred (or last) supplier at their last price. Ticked ones become an open purchase order per
/// supplier (Make Purchase Orders). TinapayanHub's Reorder Stock.
/// </summary>
public sealed class ReorderState : ScreenState
{
    private readonly IPurchaseOrderQueries _queries;
    private readonly IPurchaseOrderEditor _editor;
    private readonly PurchaseOrdersState _view;

    internal ReorderState(IPurchaseOrderQueries queries, IPurchaseOrderEditor editor, PurchaseOrdersState view, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _view = view;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(async () => Rows = [.. (await _queries.ReorderAsync(CancellationToken.None)).Select(l => new ReorderRow(l))]));
        MakeCommand = new ScreenCommand(() => RunSafelyAsync(MakeAsync), () => Rows.Any(r => r.IsPicked));
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand MakeCommand { get; }

    private IReadOnlyList<ReorderRow> _rows = [];

    public IReadOnlyList<ReorderRow> Rows { get => _rows; private set => RaiseAndSetIfChanged(ref _rows, value); }

    private async Task MakeAsync()
    {
        var picked = Rows.Where(r => r.IsPicked).ToList();
        if (picked.FirstOrDefault(r => r.Line.SupplierId is null) is { } none)
        {
            throw new BusinessRuleException($"{none.Line.Name} has no supplier: give it a preferred one on the Items screen.");
        }

        var ids = await _editor.MakeOrdersAsync(
            new MakeOrdersRequest([.. picked.Select(r => new MakeOrderLine(r.Line.ItemId, r.Line.SupplierId!.Value, r.Line.UnitId, r.Quantity ?? r.Line.Suggested, r.Line.UnitPrice ?? 0m, r.Line.VatType, r.Line.TaxRate))]),
            CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        await _view.OpenMadeAsync(ids);
        SuccessMessage = ids.Count == 1 ? "1 purchase order made: goods can come against it." : $"{ids.Count} purchase orders made: goods can come against them.";
    }
}

/// <summary>An item due in Reorder Stock, ticked to order it, its quantity typed over the suggestion.</summary>
public sealed class ReorderRow(ReorderLine line) : ObservableRow
{
    public ReorderLine Line { get; } = line;

    private bool _isPicked = line.SupplierId is not null;

    public bool IsPicked { get => _isPicked; set => RaiseAndSetIfChanged(ref _isPicked, value); }

    private decimal? _quantity = line.Suggested;

    public decimal? Quantity { get => _quantity; set => RaiseAndSetIfChanged(ref _quantity, value); }
}
