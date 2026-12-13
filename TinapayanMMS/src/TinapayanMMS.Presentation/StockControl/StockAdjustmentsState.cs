using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.StockControl;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.StockControl;

/// <summary>
/// The Wastage or Adjustments view: the forms of its kind in a list by step (Drafts, To Approve, Done) beside a tab for each
/// one open. <see cref="WastageState"/> and <see cref="AdjustmentsState"/> are its two kinds.
/// </summary>
public abstract class StockAdjustmentsState : RecordViewState<StockAdjustmentForm>, IFormsListHost
{
    public const string DraftsFolder = "Drafts";
    public const string ToApproveFolder = "To Approve";
    public const string DoneFolder = "Done";

    private readonly IStockAdjustmentQueries _queries;
    private readonly IStockAdjustmentEditor _editor;
    private readonly IStockControlQueries _choices;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    private protected StockAdjustmentsState(
        AdjustmentKind kind, StockAdjustmentServices services, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(services);
        Kind = kind;
        _queries = services.Queries;
        _editor = services.Editor;
        _choices = services.Choices;
        _user = user;
        _clock = clock;
        _logger = logger;
        var folders = new[] { DraftsFolder, ToApproveFolder, DoneFolder };
        List = new FormsList(this, new FormTree(folders, new HashSet<string>(folders)), kind == AdjustmentKind.Wastage ? "New wastage report" : "New adjustment", DraftsFolder);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => List.NewInList());
    }

    public AdjustmentKind Kind { get; }

    public FormsList List { get; }

    public IReadOnlyList<StockAdjustmentSummary> Summaries { get; private set; } = [];

    public StockControlChoices Choices { get; private set; } = new([], [], [], []);

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override StockAdjustmentForm NewForm() => new(this, _queries, _editor, _user, _logger);

    private static FormListEntry EntryOf(StockAdjustmentSummary a) => new(
        a.Id,
        a.Number ?? "Draft",
        $"{a.AdjustedOn.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)} · {a.CreatedBy}",
        a.Status switch
        {
            AdjustmentStatus.Draft => DraftsFolder,
            AdjustmentStatus.Submitted => ToApproveFolder,
            _ => DoneFolder,
        },
        $"{a.AdjustedOn:yyyy-MM-dd}/{a.Number}/{a.Id:D9}",
        a.UpdatedAt,
        a.Status == AdjustmentStatus.Draft);

    private async Task LoadAsync()
    {
        var choices = await _choices.GetChoicesAsync(CancellationToken.None);
        var summaries = await _queries.ListAsync(Kind, CancellationToken.None);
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
        if (Summaries.FirstOrDefault(r => r.Id == id) is { } found)
        {
            OpenInTab(id, keep, form => form.Pick(found));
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
        if (Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } found)
        {
            return false;
        }

        OpenRecord(found.Id);
        return true;
    }

    internal Task DeleteAsync(int id, StockAdjustmentForm? asker) =>
        DeleteRecordAsync(id, asker, "Delete this draft? This can't be undone.", () => _editor.DeleteAsync(id, CancellationToken.None));

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

    void IFormsListHost.KeepOpen(int id) => OpenFromList(id, keep: true);

    void IFormsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IFormsListHost.DeleteAsync(int id) => DeleteAsync(id, Form);
}

/// <summary>The wastage reports' and adjustments' use cases, with Stock Control's choices: what each of their views reads and writes through.</summary>
public sealed record StockAdjustmentServices(IStockAdjustmentQueries Queries, IStockAdjustmentEditor Editor, IStockControlQueries Choices);

/// <summary>The Wastage view (WR).</summary>
public sealed class WastageState(StockAdjustmentServices services, CurrentUserState user, TimeProvider clock, ILogger logger)
    : StockAdjustmentsState(AdjustmentKind.Wastage, services, user, clock, logger);

/// <summary>The Adjustments view (ADJ).</summary>
public sealed class AdjustmentsState(StockAdjustmentServices services, CurrentUserState user, TimeProvider clock, ILogger logger)
    : StockAdjustmentsState(AdjustmentKind.Adjustment, services, user, clock, logger);
