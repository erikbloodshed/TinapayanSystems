using System.Globalization;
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
/// The Returns view (docs/adr/0050): the returns, to suppliers and to storage, in a list, drafts and returned, beside a strip
/// of tabs, each a return's form (StockReturnForm), as Purchase Orders has them. The search finds a supplier's or a
/// department's returns by its name.
/// </summary>
public sealed class StockReturnsState : RecordViewState<StockReturnForm>, IFormsListHost
{
    public const string DraftsFolder = "Drafts";
    public const string ReturnedFolder = "Returned";

    private readonly IStockReturnQueries _queries;
    private readonly IStockReturnEditor _editor;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public StockReturnsState(IStockReturnQueries queries, IStockReturnEditor editor, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _user = user;
        _clock = clock;
        _logger = logger;
        List = new FormsList(this, new FormTree([DraftsFolder, ReturnedFolder], new HashSet<string> { DraftsFolder }), "New return", DraftsFolder);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => List.NewInList());
    }

    public FormsList List { get; }

    public IReadOnlyList<StockReturnSummary> Summaries { get; private set; } = [];

    public StockReturnChoices Choices { get; private set; } = new([], [], [], [], [], ReceivingFields.Default);

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override StockReturnForm NewForm() => new(this, _queries, _editor, _user, _logger);

    /// <summary>Its status in words: "Draft", "Returned".</summary>
    public static string StatusText(ReturnStatus status) => StockReturnRules.CanEdit(status) ? "Draft" : "Returned";

    // Who it's for first, so a search by the name finds it; then which way it goes, its reference, its day, and whether it waits.
    private static FormListEntry EntryOf(StockReturnSummary r)
    {
        var way = r.Direction == ReturnDirection.ToSupplier ? "to supplier" : "to storage";
        var reference = r.Reference is { } text ? $" · {text}" : null;
        var waits = r.Status == ReturnStatus.Draft && r.Waits ? " · to return" : null;
        return new(
            r.Id,
            r.Number,
            $"{r.Party} · {way}{reference} · {r.ReturnedOn.ToString("MMM d", CultureInfo.CurrentCulture)}{waits}",
            r.Status == ReturnStatus.Returned ? ReturnedFolder : DraftsFolder,
            $"{r.ReturnedOn:yyyy-MM-dd}/{r.Number}/{r.Id:D9}",
            r.UpdatedAt,
            false);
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

        if (List.VisibleEntries.All(e => e.Id != id))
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
            id, asker, "Delete this draft return? This can't be undone, and its number isn't used again.",
            () => _editor.DeleteAsync(
                asker is { EditingId: var opened } && opened == id ? asker.DeleteStep : new StockReturnStep(id, SavedVersionRules.OpenedAs(Summaries.FirstOrDefault(r => r.Id == id)?.UpdatedAt)),
                CancellationToken.None));

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

    void IFormsListHost.KeepOpen(int id) => OpenFromList(id, keep: true);

    void IFormsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IFormsListHost.DeleteAsync(int id) => DeleteAsync(id, Form);
}
