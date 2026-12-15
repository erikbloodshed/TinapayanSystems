using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Purchasing;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>
/// The Purchase Orders view: the orders in a list by step beside a strip of tabs, each an order's form (PurchaseOrderForm),
/// as Receiving has them; and Reorder Stock (<see cref="Reorder"/>), which makes drafts of what's due.
/// </summary>
public sealed class PurchaseOrdersState : RecordViewState<PurchaseOrderForm>, IFormsListHost
{
    public const string DraftsFolder = "Drafts";
    public const string ToApproveFolder = "To Approve";
    public const string DeclinedFolder = "Declined";
    public const string ApprovedFolder = "Approved";
    public const string OpenFolder = "Open";
    public const string CompletedFolder = "Completed";
    public const string CancelledFolder = "Cancelled";

    private readonly IPurchaseOrderQueries _queries;
    private readonly IPurchaseOrderEditor _editor;
    private readonly IPurchaseOrderStockEditor _stock;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public PurchaseOrdersState(
        IPurchaseOrderQueries queries, IPurchaseOrderEditor editor, IPurchaseOrderStockEditor stock, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _stock = stock;
        _user = user;
        _clock = clock;
        _logger = logger;
        List = new FormsList(
            this,
            new FormTree([DraftsFolder, ToApproveFolder, DeclinedFolder, ApprovedFolder, OpenFolder, CompletedFolder, CancelledFolder], new HashSet<string> { DraftsFolder, ToApproveFolder }),
            "New order",
            DraftsFolder);
        Reorder = new ReorderState(queries, editor, this, logger);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => List.NewInList());
    }

    public FormsList List { get; }

    public ReorderState Reorder { get; }

    public IReadOnlyList<PurchaseOrderSummary> Summaries { get; private set; } = [];

    public PurchasingChoices Choices { get; private set; } = new([], [], [], [], [], [], [], 0m);

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override PurchaseOrderForm NewForm() => new(this, _queries, _editor, _stock, _user, _logger);

    /// <summary>A step in words: "Partly received"; received in full and completed short are both "Completed".</summary>
    public static string StepText(PurchaseOrderStatus status) => status switch
    {
        PurchaseOrderStatus.PartlyReceived => "Partly received",
        PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort => "Completed",
        _ => status.ToString(),
    };

    private static string FolderOf(PurchaseOrderStatus status) => status switch
    {
        PurchaseOrderStatus.Draft => DraftsFolder,
        PurchaseOrderStatus.Submitted => ToApproveFolder,
        PurchaseOrderStatus.Declined => DeclinedFolder,
        PurchaseOrderStatus.Approved => ApprovedFolder,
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
            o.Status == PurchaseOrderStatus.Draft && o.Number is null);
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
                : "Delete this draft purchase order? This can't be undone.",
            () => _editor.DeleteAsync(
                asker is { EditingId: var opened } && opened == id ? asker.DeleteStep : new PurchaseOrderStep(id, SavedVersionRules.OpenedAs(Summaries.FirstOrDefault(o => o.Id == id)?.UpdatedAt)),
                CancellationToken.None));

    private PurchaseOrderFormSnapshot? _copying;

    /// <summary>Copy: a new draft like <paramref name="copy"/>, in the list's drafts as New does.</summary>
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

    /// <summary>The drafts Make Purchase Orders made, each opened in a tab of its own.</summary>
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
/// Reorder Stock: the items at or below their reorder point, counting what's on order, each with a suggestion in its
/// purchasing unit from its preferred (or last) supplier at their last price. Ticked ones become a draft purchase order per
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
            new MakeOrdersRequest([.. picked.Select(r => new MakeOrderLine(r.Line.ItemId, r.Line.SupplierId!.Value, r.Line.UnitId, r.Quantity ?? r.Line.Suggested, r.Line.UnitPrice ?? 0m))]),
            CancellationToken.None);
        await LoadCommand.ExecuteAsync();
        await _view.OpenMadeAsync(ids);
        SuccessMessage = ids.Count == 1 ? "1 draft purchase order made." : $"{ids.Count} draft purchase orders made.";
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
