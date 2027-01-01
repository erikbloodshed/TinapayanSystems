using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockReturns;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.StockReturns;

/// <summary>
/// The Returns view (docs/adr/0050): the returns, to suppliers and to storage, in a table beside a strip
/// of tabs, each a return's form (StockReturnForm), as Purchase Orders has them. The search finds a supplier's or a
/// department's returns by its name.
/// </summary>
public sealed class StockReturnsState : RecordViewState<StockReturnForm>, IFormsListHost
{
    private readonly IStockReturnQueries _queries;
    private readonly IStockReturnEditor _editor;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public StockReturnsState(IStockReturnQueries queries, IStockReturnEditor editor, CurrentUserState user, IViewStateStore viewStateStore, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _user = user;
        _clock = clock;
        _logger = logger;
        List = new FormsList(this, viewStateStore, "Returns", "New return");
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = new ScreenCommand(() => AfterUnsavedChangesAsync(() => List.NewInList()));
        OpenBlank();
    }

    public FormsList List { get; }

    public IReadOnlyList<StockReturnSummary> Summaries { get; private set; } = [];

    public StockReturnChoices Choices { get; private set; } = new([], [], [], [], [], ReceivingFields.Default);

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override Action<StockReturnForm> StartBlank => static form => form.StartNew();

    protected override StockReturnForm NewForm() => new(this, _queries, _editor, _user, _logger);

    /// <summary>Its status in words: "Draft", "Returned".</summary>
    public static string StatusText(ReturnStatus status) => StockReturnRules.CanEdit(status) ? "Draft" : "Returned";

    /// <summary>What it comes to, for its badge.</summary>
    public static FormTone ToneOf(ReturnStatus status) => StockReturnRules.CanEdit(status) ? FormTone.Draft : FormTone.Done;

    // About it: who it's for, which way it goes and its reference, which the search finds it by.
    private static FormListEntry EntryOf(StockReturnSummary r)
    {
        var way = r.Direction == ReturnDirection.ToSupplier ? "to supplier" : "to storage";
        return new(
            r.Id,
            r.Number,
            StatusText(r.Status),
            ToneOf(r.Status),
            (int)r.Status,
            r.ReturnedOn,
            r.Reference is { } reference ? $"{r.Party} · {way} · {reference}" : $"{r.Party} · {way}",
            r is { Status: ReturnStatus.Draft, Waits: true } ? "To return" : null);
    }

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
        if (Summaries.FirstOrDefault(r => r.Id == id) is { } stockReturn)
        {
            OpenInTab(id, keep, form => form.Pick(stockReturn));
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
        }

        OpenFromList(id);
    }

    public override bool OpenByName(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } stockReturn)
        {
            return false;
        }

        OpenRecord(stockReturn.Id);
        return true;
    }

    internal Task DeleteAsync(int id, StockReturnForm? asker) =>
        DeleteRecordAsync(
            id, asker, "Delete this draft return? This cannot be undone.",
            () => _editor.DeleteAsync(
                asker is { EditingId: var opened } && opened == id ? asker.DeleteStep : new StockReturnStep(id, SavedVersionRules.OpenedAs(Summaries.FirstOrDefault(r => r.Id == id)?.UpdatedAt)),
                CancellationToken.None));

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

    void IFormsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IFormsListHost.DeleteAsync(int id) => DeleteAsync(id, Form);
}
