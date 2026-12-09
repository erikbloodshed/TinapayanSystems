using System.Globalization;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Requisitions;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Requisitions;

/// <summary>
/// The Requisitions view: the material requisitions in a list by step beside a strip of tabs, each a requisition's form
/// (RequisitionForm), as Purchase Orders has them. The search finds a job order's requisitions by its reference.
/// </summary>
public sealed class RequisitionsState : RecordViewState<RequisitionForm>, IFormsListHost
{
    public const string DraftsFolder = "Drafts";
    public const string ToApproveFolder = "To Approve";
    public const string RejectedFolder = "Rejected";
    public const string ToReleaseFolder = "To Release";
    public const string DoneFolder = "Done";

    private readonly IRequisitionQueries _queries;
    private readonly IRequisitionEditor _editor;
    private readonly Releasing _releasing;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public RequisitionsState(
        IRequisitionQueries queries, IRequisitionEditor editor, Releasing releasing, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _releasing = releasing;
        _user = user;
        _clock = clock;
        _logger = logger;
        List = new FormsList(
            this,
            new FormTree([DraftsFolder, ToApproveFolder, RejectedFolder, ToReleaseFolder, DoneFolder], new HashSet<string> { DraftsFolder, ToApproveFolder, ToReleaseFolder }),
            "New requisition",
            DraftsFolder);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => List.NewInList());
    }

    public FormsList List { get; }

    public IReadOnlyList<RequisitionSummary> Summaries { get; private set; } = [];

    public RequisitionChoices Choices { get; private set; } = new([], [], []);

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override Trees.RecordList ViewList => List;

    protected override RequisitionForm NewForm() => new(this, _queries, _editor, _user, _logger);

    /// <summary>A form's Release panel.</summary>
    internal ReleaseState NewRelease(RequisitionForm form) => _releasing.For(form);

    /// <summary>A step in words: "Partly released".</summary>
    public static string StepText(RequisitionStatus status) => status switch
    {
        RequisitionStatus.PartlyReleased => "Partly released",
        RequisitionStatus.ClosedShort => "Closed short",
        _ => status.ToString(),
    };

    private static string FolderOf(RequisitionStatus status) => status switch
    {
        RequisitionStatus.Draft => DraftsFolder,
        RequisitionStatus.Submitted => ToApproveFolder,
        RequisitionStatus.Rejected => RejectedFolder,
        RequisitionStatus.Approved or RequisitionStatus.PartlyReleased => ToReleaseFolder,
        _ => DoneFolder,
    };

    // Its job order first, so a search by the reference finds it; then when it's needed and who asked.
    private static FormListEntry EntryOf(RequisitionSummary r)
    {
        var step = r.Status is RequisitionStatus.PartlyReleased or RequisitionStatus.Released or RequisitionStatus.ClosedShort or RequisitionStatus.Cancelled
            ? $" · {StepText(r.Status)}"
            : null;
        return new(
            r.Id,
            r.Number ?? "Draft",
            $"{r.JobOrder} · needed {r.NeededOn.ToString("MMM d", CultureInfo.CurrentCulture)}{(r.CreatedBy is { } by ? $" · {by}" : null)}{step}",
            FolderOf(r.Status),
            $"{r.RequestedOn:yyyy-MM-dd}/{r.Number}/{r.Id:D9}",
            r.UpdatedAt,
            r.Status == RequisitionStatus.Draft && r.Number is null);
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
        if (Summaries.FirstOrDefault(r => r.Id == id) is { } requisition)
        {
            OpenInTab(id, keep, form => form.Pick(requisition));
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
        if (Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } requisition)
        {
            return false;
        }

        OpenRecord(requisition.Id);
        return true;
    }

    internal Task DeleteAsync(int id, RequisitionForm? asker) =>
        DeleteRecordAsync(id, asker, "Delete this draft requisition? This can't be undone.", () => _editor.DeleteAsync(id, CancellationToken.None));

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

    void IFormsListHost.KeepOpen(int id) => OpenFromList(id, keep: true);

    void IFormsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IFormsListHost.DeleteAsync(int id) => DeleteAsync(id, Form);
}
