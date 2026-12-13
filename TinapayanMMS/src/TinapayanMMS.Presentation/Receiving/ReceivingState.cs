using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Receiving;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Receiving;

/// <summary>
/// The Receiving view: the receiving reports in a list by step (Drafts, Posted) beside a strip of tabs, each a receipt's form
/// of its own (ReceiptForm), as the Items view has them. The view keeps what every form reads (the receipts, the items with
/// their units, the places and suppliers) and the load that brings them, which keeps what's typed into each form.
/// </summary>
public sealed class ReceivingState : RecordViewState<ReceiptForm>, IFormsListHost
{
    public const string DraftsFolder = "Drafts";
    public const string PostedFolder = "Posted";

    private readonly IReceiptQueries _queries;
    private readonly IReceiptEditor _editor;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public ReceivingState(IReceiptQueries queries, IReceiptEditor editor, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        User = user;
        _clock = clock;
        _logger = logger;
        List = new FormsList(this, new FormTree([DraftsFolder, PostedFolder], new HashSet<string> { DraftsFolder, PostedFolder }), "New receipt", DraftsFolder);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => List.NewInList());
    }

    public FormsList List { get; }

    /// <summary>Who is signed in: where their new lines are put away (<see cref="CurrentUserState.StartingLocation"/>).</summary>
    internal CurrentUserState User { get; }

    public IReadOnlyList<ReceiptSummary> Summaries { get; private set; } = [];

    public ReceivingChoices Choices { get; private set; } = new([], [], [], []);

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override ReceiptForm NewForm() => new(this, _queries, _editor, _logger);

    private static FormListEntry EntryOf(ReceiptSummary r) => new(
        r.Id,
        r.Number ?? "Draft",
        $"{r.ReceivedOn.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)} · {r.Supplier}",
        r.Status == ReceiptStatus.Draft ? DraftsFolder : PostedFolder,
        $"{r.ReceivedOn:yyyy-MM-dd}/{r.Number}/{r.Id:D9}",
        r.UpdatedAt,
        r.Status == ReceiptStatus.Draft);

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
        if (Summaries.FirstOrDefault(r => r.Id == id) is { } receipt)
        {
            OpenInTab(id, keep, form => form.Pick(receipt));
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
        if (Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } receipt)
        {
            return false;
        }

        OpenRecord(receipt.Id);
        return true;
    }

    /// <summary>Deletes a draft once it's confirmed, asked as <paramref name="asker"/>'s question; its tab closes.</summary>
    internal Task DeleteAsync(int id, ReceiptForm? asker) =>
        DeleteRecordAsync(id, asker, "Delete this draft receipt? This can't be undone.", () => _editor.DeleteAsync(id, CancellationToken.None));

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

    void IFormsListHost.KeepOpen(int id) => OpenFromList(id, keep: true);

    void IFormsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IFormsListHost.DeleteAsync(int id) => DeleteAsync(id, Form);
}
