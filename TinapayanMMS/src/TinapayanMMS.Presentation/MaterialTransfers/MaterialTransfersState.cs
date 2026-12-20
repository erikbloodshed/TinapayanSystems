using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.MaterialTransfers;

/// <summary>
/// The material transfers' use cases, and the departments a form's Department picker adds to (MaterialTransfersState).
/// </summary>
public sealed class Transferring(IMaterialTransferQueries queries, IMaterialTransferEditor editor, IDepartmentEditor departments)
{
    public IMaterialTransferQueries Queries => queries;

    public IMaterialTransferEditor Editor => editor;

    /// <summary>Adds a department of that name, in use (Settings' Edit right).</summary>
    internal Task AddDepartmentAsync(string name) => departments.SaveAsync(new([new DepartmentDetail(0, name, true)], [], []), CancellationToken.None);
}

/// <summary>
/// The Material Transfers view (docs/adr/0050): the transfers in a list, drafts and transferred, beside a strip of tabs, each
/// a transfer's form (MaterialTransferForm), as Purchase Orders has them. The search finds a department's transfers by its
/// name, or one by its slip.
/// </summary>
public sealed class MaterialTransfersState : RecordViewState<MaterialTransferForm>, IFormsListHost
{
    public const string DraftsFolder = "Drafts";
    public const string TransferredFolder = "Transferred";

    private readonly Transferring _transferring;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;
    private readonly ILogger _logger;

    public MaterialTransfersState(Transferring transferring, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _transferring = transferring;
        _user = user;
        _clock = clock;
        _logger = logger;
        List = new FormsList(this, new FormTree([DraftsFolder, TransferredFolder], new HashSet<string> { DraftsFolder }), "New transfer", DraftsFolder);
        LoadCommand = new ScreenCommand(() => Runner.RunLoadAsync(LoadAsync));
        NewCommand = ScreenCommand.Of(() => List.NewInList());
    }

    public FormsList List { get; }

    public IReadOnlyList<MaterialTransferSummary> Summaries { get; private set; } = [];

    public MaterialTransferChoices Choices { get; private set; } = new([], [], [], [], [], ReceivingFields.Default, false);

    public IReadOnlyList<FormListEntry> Entries { get; private set; } = [];

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override ScreenCommand LoadCommand { get; }

    public override ScreenCommand NewCommand { get; }

    protected override RecordList ViewList => List;

    protected override MaterialTransferForm NewForm() => new(this, _transferring.Queries, _transferring.Editor, _user, _logger);

    /// <summary>
    /// Adds a department of that name (Settings' Edit right), as a form's Department picker offers to, and reads the view
    /// again, so the forms list it: the department, or null if it isn't there after all.
    /// </summary>
    internal async Task<DepartmentDetail?> AddDepartmentAsync(string name)
    {
        await _transferring.AddDepartmentAsync(name);
        await LoadCommand.ExecuteAsync();
        return Choices.Departments.FirstOrDefault(d => string.Equals(d.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Its status in words: "Draft", "Transferred".</summary>
    public static string StatusText(MaterialTransferStatus status) => MaterialTransferRules.CanEdit(status) ? "Draft" : "Transferred";

    // Its department first, so a search by the name finds it; then its slip's number, its day, and whether it waits.
    private static FormListEntry EntryOf(MaterialTransferSummary t)
    {
        var slip = t.SlipNumber is { } number ? $" · slip {number}" : null;
        var waits = t.Status == MaterialTransferStatus.Draft && t.Waits ? " · to transfer" : null;
        return new(
            t.Id,
            t.Number,
            $"{t.Department}{slip} · {t.TransferredOn.ToString("MMM d", CultureInfo.CurrentCulture)}{waits}",
            t.Status == MaterialTransferStatus.Transferred ? TransferredFolder : DraftsFolder,
            $"{t.TransferredOn:yyyy-MM-dd}/{t.Number}/{t.Id:D9}",
            t.UpdatedAt,
            false);
    }

    private async Task LoadAsync()
    {
        var choices = await _transferring.Queries.GetChoicesAsync(CancellationToken.None);
        var summaries = await _transferring.Queries.ListAsync(CancellationToken.None);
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
        if (Summaries.FirstOrDefault(r => r.Id == id) is { } transfer)
        {
            OpenInTab(id, keep, form => form.Pick(transfer));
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
        if (Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } transfer)
        {
            return false;
        }

        OpenRecord(transfer.Id);
        return true;
    }

    internal Task DeleteAsync(int id, MaterialTransferForm? asker) =>
        DeleteRecordAsync(
            id, asker, "Delete this draft transfer? This can't be undone, and its number isn't used again.",
            () => _transferring.Editor.DeleteAsync(
                asker is { EditingId: var opened } && opened == id ? asker.DeleteStep : new MaterialTransferStep(id, SavedVersionRules.OpenedAs(Summaries.FirstOrDefault(t => t.Id == id)?.UpdatedAt)),
                CancellationToken.None));

    int? IFormsListHost.ShowingId => Form?.SelectedId;

    void IFormsListHost.Pick(int id) => OpenFromList(id);

    void IFormsListHost.KeepOpen(int id) => OpenFromList(id, keep: true);

    void IFormsListHost.StartNew() => OpenDraft(form => form.StartNew());

    Task IFormsListHost.DeleteAsync(int id) => DeleteAsync(id, Form);
}
