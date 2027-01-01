using System.Globalization;
using Tinapayan.Shared.Core.Interfaces;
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
/// The Purchase Orders view: the orders in a table (FormsList) beside a strip of tabs, each an order's form (PurchaseOrderForm),
/// a new one among the open ones as it's typed; and Reorder Stock (<see cref="Reorder"/>), which makes orders of what's due.
/// </summary>
public sealed class PurchaseOrdersState : RecordViewState<PurchaseOrderForm>, IFormsListHost
{
    private readonly IPurchaseOrderQueries _queries;
    private readonly IPurchaseOrderEditor _editor;
    private readonly IPurchaseOrderStockEditor _stock;
    private readonly IItemEditor _items;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public PurchaseOrdersState(
        IPurchaseOrderQueries queries, PurchaseOrderEditors editors, CurrentUserState user, IViewStateStore viewStateStore, TimeProvider clock, ILogger logger)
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
        List = new FormsList(this, viewStateStore, "PurchaseOrders", "New order");
        Unreceived = new FormsFilter("Unreceived", order => IsUnreceived(order.Step));
        Recent = new FormsFilter("Recent", order => order.Date > Today.AddDays(-RecentDays));
        Reorder = new ReorderState(queries, _editor, this, logger);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = new ScreenCommand(() => AfterUnsavedChangesAsync(() => List.NewInList()));
        OpenBlank();
    }

    public FormsList List { get; }

    /// <summary>The orders with goods still to come.</summary>
    public FormsFilter Unreceived { get; }

    /// <summary>The orders of the last <see cref="RecentDays"/> days.</summary>
    public FormsFilter Recent { get; }

    public const int RecentDays = 30;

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

    protected override Action<PurchaseOrderForm> StartBlank => static form => form.StartNew();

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

    /// <summary>What the step comes to, for its badge.</summary>
    public static FormTone ToneOf(PurchaseOrderStatus status) => PurchaseOrderRules.Now(status) switch
    {
        PurchaseOrderStatus.Placed => FormTone.Open,
        PurchaseOrderStatus.PartlyReceived => FormTone.Partial,
        PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort => FormTone.Done,
        _ => FormTone.Cancelled,
    };

    // A part received order, or one completed short, says how much has come. Only one never numbered is deleted from the list:
    // a numbered one is an administrator's to delete, from its form (docs/adr/0027).
    private static FormListEntry EntryOf(PurchaseOrderSummary o) => new(
        o.Id,
        o.Number,
        StepText(o.Status, o.AllIn),
        ToneOf(o.Status),
        StepOf(o),
        o.OrderedOn,
        o.Supplier,
        o.Status is PurchaseOrderStatus.PartlyReceived or PurchaseOrderStatus.ClosedShort ? $"{o.ReceivedPercent.ToString(CultureInfo.CurrentCulture)}% received" : null,
        CanDelete: o.Number is null);

    // The steps as an order goes through them: what's still open comes first.
    private const int OpenStep = 0;
    private const int PartlyReceivedStep = 1;

    /// <summary>Whether <paramref name="order"/> has goods still to come.</summary>
    internal static bool IsUnreceived(PurchaseOrderSummary order) => IsUnreceived(StepOf(order));

    private static bool IsUnreceived(int step) => step is OpenStep or PartlyReceivedStep;

    private static int StepOf(PurchaseOrderSummary o) => PurchaseOrderRules.Now(o.Status) switch
    {
        PurchaseOrderStatus.Placed => OpenStep,
        PurchaseOrderStatus.PartlyReceived => o.AllIn ? 2 : PartlyReceivedStep,
        PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort => 3,
        _ => 4,
    };

    private async Task LoadAsync()
    {
        var (choices, summaries) = await BothAsync(_queries.GetChoicesAsync(CancellationToken.None), _queries.ListAsync(CancellationToken.None));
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

        // One open already keeps the list as it's searched: going back to its tab isn't looking for it.
        if (List.Find(id) is null && Tabs.Holding(id) is null)
        {
            List.SearchText = string.Empty;
            List.Filter = null;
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
                ? $"Delete {number}? Its unsaved receipts go with it. This cannot be undone."
                : "Delete this purchase order? This cannot be undone.",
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

    /// <summary>Copy: a new order like the one in <paramref name="form"/>, less any changes thrown away first, in the list as New does.</summary>
    internal Task CopyAsync(PurchaseOrderForm form) => AfterUnsavedChangesAsync(() =>
    {
        _copying = form.Snapshot();
        try
        {
            List.NewInList();
        }
        finally
        {
            _copying = null;
        }
    });

    /// <summary>
    /// The orders Make Purchase Orders made, each opened in a tab of its own. False when the list couldn't be read, or the window has no
    /// room for more tabs, so they weren't all opened: Reorder Stock says so, as no page of this view's is up to.
    /// </summary>
    internal async Task<bool> OpenMadeAsync(IReadOnlyList<int> ids)
    {
        await LoadCommand.ExecuteAsync();
        foreach (var id in ids)
        {
            OpenFromList(id, keep: true);
        }

        return ids.All(id => Tabs.Holding(id) is not null);
    }

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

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
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        MakeCommand = new ScreenCommand(() => RunSafelyAsync(MakeAsync), () => Rows.Any(r => r.IsPicked));
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand MakeCommand { get; }

    public TableRows<ReorderRow> Rows { get; } = [];

    // The same until MMS Server has answered, though the rows are read again meanwhile: orders whose answer was lost, or that are
    // still being made, aren't made again (docs/adr/0054).
    private Guid _saveKey = Guid.NewGuid();

    // An item still due keeps its row, whatever changed but its unit: the screen is left and come back to, and reads again after a
    // save on any PC, often while a quantity is typed. The table goes by the row, so another in its place would take the box and the
    // cursor away.
    private async Task LoadAsync()
    {
        var lines = await _queries.ReorderAsync(CancellationToken.None);
        var shown = Rows.ToDictionary(r => r.Line.ItemId);
        Rows.ReplaceWith(lines.Select(l => shown.GetValueOrDefault(l.ItemId)?.ReadAgain(l) ?? new ReorderRow(l)));
    }

    // What was ordered starts afresh, if it's still due; what was left out stays left out.
    private void ForgetOrdered() => Rows.ReplaceWith(Rows.Where(r => !r.IsPicked));

    /// <summary>Orders made already without what was changed since: the rows are read again, as what was ordered is on order now.</summary>
    protected override async Task<Exception> OnActionFailedAsync(Exception failure)
    {
        if (failure is SavedSinceException)
        {
            _saveKey = Guid.NewGuid();
            ForgetOrdered();
            await LoadCommand.ExecuteAsync();
        }

        return failure;
    }

    private async Task MakeAsync()
    {
        var picked = Rows.Where(r => r.IsPicked).ToList();
        if (picked.FirstOrDefault(r => r.Line.SupplierId is null) is { } none)
        {
            throw new BusinessRuleException($"{none.Line.Name} has no supplier: give it a preferred one on the Items screen.");
        }

        var ids = await _editor.MakeOrdersAsync(
            new MakeOrdersRequest([.. picked.Select(r => new MakeOrderLine(r.Line.ItemId, r.Line.SupplierId!.Value, r.Line.UnitId, r.Quantity ?? r.Line.Suggested, r.Line.UnitPrice ?? 0m))], _saveKey),
            CancellationToken.None);
        _saveKey = Guid.NewGuid();
        ForgetOrdered();
        await LoadCommand.ExecuteAsync();
        var made = ids.Count == 1 ? "1 purchase order created" : $"{ids.Count} purchase orders created";
        if (await _view.OpenMadeAsync(ids))
        {
            SuccessMessage = $"{made}.";
        }
        else
        {
            ErrorMessage = $"{made}, but not all opened. See Purchase Orders.";
        }
    }
}

/// <summary>An item due in Reorder Stock, ticked to order it, its quantity typed over the suggestion.</summary>
public sealed class ReorderRow(ReorderLine line) : ObservableRow
{
    private ReorderLine _line = line;

    public ReorderLine Line { get => _line; private set => RaiseAndSetIfChanged(ref _line, value); }

    private bool _isPicked = line.SupplierId is not null;

    public bool IsPicked { get => _isPicked; set => RaiseAndSetIfChanged(ref _isPicked, value); }

    private decimal? _quantity = line.Suggested;

    public decimal? Quantity { get => _quantity; set => RaiseAndSetIfChanged(ref _quantity, value); }

    /// <summary>
    /// The row, with the item's figures as they are now. A tick taken off it stays off, and a quantity typed over the suggestion
    /// stays; one not touched follows the new suggestion. An item purchased in another unit now has a new row: what was typed was in
    /// the old one, and what's still in the box goes with the box.
    /// </summary>
    internal ReorderRow ReadAgain(ReorderLine line)
    {
        var isPicked = line.SupplierId is not null && (IsPicked || Line.SupplierId is null);
        if (line.UnitId != Line.UnitId)
        {
            return new(line) { IsPicked = isPicked };
        }

        IsPicked = isPicked;
        Quantity = Quantity == Line.Suggested ? line.Suggested : Quantity;
        Line = line;
        return this;
    }
}
