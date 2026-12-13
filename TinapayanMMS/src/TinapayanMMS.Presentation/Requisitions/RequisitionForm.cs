using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Receiving;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Requisitions;

/// <summary>
/// A requisition's line, typed straight into its table: the item, one of its units (its issuing unit to start with), how
/// much is asked; and, as the approver decides, how much is approved, at most what was asked.
/// </summary>
public sealed class RequisitionLineRow : ObservableRow
{
    public int LineId { get; init; }

    /// <summary>What the releases have taken against it, in standard units.</summary>
    public decimal Released { get; init; }

    private ReceivingItemChoice? _item;

    public ReceivingItemChoice? Item { get => _item; set => RaiseAndSetIfChanged(ref _item, value); }

    private UnitOfMeasureDetail? _unit;

    public UnitOfMeasureDetail? Unit { get => _unit; set => RaiseAndSetIfChanged(ref _unit, value); }

    private decimal? _quantity;

    public decimal? Quantity { get => _quantity; set => RaiseAndSetIfChanged(ref _quantity, value); }

    private decimal? _approvedQuantity;

    /// <summary>What's approved, in the line's unit: typed by the approver on a submitted requisition, kept once approved.</summary>
    public decimal? ApprovedQuantity { get => _approvedQuantity; set => RaiseAndSetIfChanged(ref _approvedQuantity, value); }

    public bool IsBlank => Item is null && Quantity is null;

    public RequisitionLineSnapshot ToSnapshot() => new(LineId, Item?.Id, Unit?.Id, Quantity);
}

public sealed record RequisitionLineSnapshot(int LineId, int? ItemId, int? UnitId, decimal? Quantity);

/// <summary>A requisition's form as one undo step holds it.</summary>
public sealed record RequisitionFormSnapshot(
    int EditingId, DateOnly RequestedOn, DateOnly NeededOn, int? DepartmentId, int? IssueFromLocationId, string Remarks, IReadOnlyList<RequisitionLineSnapshot> Lines)
    : IFormSnapshot<RequisitionFormSnapshot>
{
    private static readonly RequisitionLineSnapshot[] NoLines = [];

    public bool ShowsSameAs(RequisitionFormSnapshot other) =>
        this with { Lines = NoLines } == other with { Lines = NoLines } && Lines.SequenceEqual(other.Lines);
}

/// <summary>
/// One tab of the Requisitions view: a material requisition's form with its own undo, its lines typed straight into a table.
/// A draft or rejected one is typed into and submitted; a submitted one is approved, each line's quantity typed at most what
/// was asked, or rejected with why, by someone with the Approve right who didn't raise it; an approved one is closed short
/// or cancelled (docs/adr/0024). Releasing it is Phase 9's.
/// </summary>
public sealed class RequisitionForm : RecordScreenState<RequisitionFormSnapshot>, ITabForm, IRecordScreen, IRevertScreen, IDisposable
{
    private static readonly string[] SavedProperties =
    [
        nameof(Status), nameof(StatusText), nameof(Number), nameof(Reason), nameof(RaisedText), nameof(ApprovedText), nameof(TabTitle),
        nameof(CanEditLines), nameof(CanDecide), nameof(ShowsApproved), nameof(CanRelease),
    ];

    private readonly RequisitionsState _view;
    private readonly IRequisitionQueries _queries;
    private readonly IRequisitionEditor _editor;
    private readonly CurrentUserState _user;
    private readonly BehaviorSubject<RequisitionSummary?> _picks = new(null);
    private RequisitionDetail? _saved;

    internal RequisitionForm(RequisitionsState view, IRequisitionQueries queries, IRequisitionEditor editor, CurrentUserState user, ILogger logger)
        : base(logger)
    {
        Release = view.NewRelease(this);
        _view = view;
        _queries = queries;
        _editor = editor;
        _user = user;
        NewLine = () => Watched(new RequisitionLineRow());
        DepartmentPicker = new CategoryPicker<DepartmentDetail>(
            () => Department, department => AsUndoStep(() => Department = department), () => Departments, d => d.Name,
            () => DepartmentSearchText, text => DepartmentSearchText = text, AskToAddDepartmentAsync, view.AddDepartmentAsync, RunSafelyAsync,
            message => SuccessMessage = message, ex => ShowFailure(ex), allowEmpty: false);
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not (nameof(HasUnsavedChanges) or nameof(TabTitle)))
            {
                History.RefreshDirty();
            }
        };
        WatchForSave(Lines);
        History.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(History.IsDirty))
            {
                RaisePropertyChanged(nameof(HasUnsavedChanges));
            }
        };
        LoadLatest(_picks, LoadDetailsAsync);

        SaveCommand = new ScreenCommand(() => RunSaveAsync(SaveAsync), () => History.IsDirty && AreDetailsReady && CanEditLines);
        SubmitCommand = new ScreenCommand(() => RunSafelyAsync(SubmitAsync), () => AreDetailsReady && CanEditLines);
        ApproveCommand = new ScreenCommand(() => RunWithConfirmationAsync($"Approve {Number} as the Approved column has it?", ApproveAsync), () => CanDecide);
        RejectCommand = new ScreenCommand(
            () => AskedAsync("Reject", "Why is it rejected?", reason => StepAsync(_editor.RejectAsync, reason, "rejected")), () => CanDecide);
        CloseShortCommand = new ScreenCommand(
            () => AskedAsync("Close Short", "Why won't the rest be released?", reason => StepAsync(_editor.CloseShortAsync, reason, "closed short")),
            () => !History.IsDirty && CanEdit && RequisitionRules.IsOpen(Status));
        CancelCommand = new ScreenCommand(
            () => AskedAsync("Cancel Requisition", "Why is it cancelled?", reason => StepAsync(_editor.CancelAsync, reason, "cancelled")),
            () => !History.IsDirty && CanEdit && Status is RequisitionStatus.Submitted or RequisitionStatus.Approved or RequisitionStatus.Rejected
                && Lines.All(l => l.Released == 0m));
        DeleteCommand = new ScreenCommand(() => _view.DeleteAsync(EditingId, this), () => EditingId != 0 && Number is null && CanEdit);
        RevertCommand = new ScreenCommand(() => RunSafelyAsync(RevertToSavedAsync), () => History.IsDirty);
        RemoveLineCommand = ScreenCommand.Of(() => Lines.Remove(SelectedLine!), () => SelectedLine is not null && CanEditLines);
        ReleaseCommand = new ScreenCommand(StartReleaseAsync, () => CanRelease && !IsReleasing);
    }

    /// <summary>The Release panel: the lots proposed for what's still to be released, posted as a release.</summary>
    public ReleaseState Release { get; }

    /// <summary>Opens the Release panel, its lots proposed afresh.</summary>
    public ScreenCommand ReleaseCommand { get; }

    private bool _isReleasing;

    /// <summary>Whether the Release panel shows.</summary>
    public bool IsReleasing { get => _isReleasing; private set => RaiseAndSetIfChanged(ref _isReleasing, value); }

    /// <summary>
    /// Whether the signed-in user may release against it: Releases' Edit right, an approved requisition with something left,
    /// nothing typed.
    /// </summary>
    public bool CanRelease => AreDetailsReady && !History.IsDirty && RequisitionRules.IsOpen(Status) && _user.CanEdit(AccessArea.Releases);

    internal DateOnly Today => _view.Today;

    public void CloseRelease() => IsReleasing = false;

    private async Task StartReleaseAsync()
    {
        IsReleasing = true;
        await Release.LoadCommand.ExecuteAsync();
    }

    // A release posted from the panel: the panel closes, and the requisition shows what it took.
    internal async Task ReleasedAsync(string? number)
    {
        IsReleasing = false;
        await ShowSavedAsync(EditingId);
        SuccessMessage = $"{number ?? "The release"} is posted: its lots are out of stock.";
    }

    public RequisitionChoices Choices => _view.Choices;

    public ScreenCommand LoadCommand => _view.LoadCommand;

    public ScreenCommand NewCommand => _view.NewCommand;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand SubmitCommand { get; }

    public ScreenCommand ApproveCommand { get; }

    public ScreenCommand RejectCommand { get; }

    public ScreenCommand CloseShortCommand { get; }

    public ScreenCommand CancelCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand RevertCommand { get; }

    public ScreenCommand RemoveLineCommand { get; }

    /// <summary>A step's reason, asked of the page; null when the user thinks better of it.</summary>
    public Interaction<TextPromptRequest, string?> AskReason { get; } = new();

    public int RecordId => SelectedId ?? EditingId;

    public string TabTitle => _saved?.Number ?? (EditingId == 0 ? "New requisition" : "Draft requisition");

    private int? _selectedId;

    public int? SelectedId
    {
        get => _selectedId;
        private set
        {
            if (RaiseAndSetIfChanged(ref _selectedId, value))
            {
                RaisePropertyChanged(nameof(RecordId));
                _view.FormShowsAnother(this, value is not null);
            }
        }
    }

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

    private bool _areDetailsReady = true;

    public bool AreDetailsReady { get => _areDetailsReady; private set => RaiseAndSetIfChanged(ref _areDetailsReady, value); }

    public RequisitionStatus Status => _saved?.Status ?? RequisitionStatus.Draft;

    public string? Number => _saved?.Number;

    public string StatusText => RequisitionsState.StepText(Status);

    public string? Reason => _saved?.Reason;

    public string? RaisedText => _saved?.CreatedBy;

    public string? ApprovedText => _saved is { ApprovedBy: { } by, ApprovedAt: { } at } ? $"{by}, {at.ToString("MMM d", CultureInfo.CurrentCulture)}" : null;

    public bool CanEdit => _user.CanEdit(AccessArea.Requisitions);

    public bool CanEditLines => CanEdit && RequisitionRules.CanEditLines(Status);

    /// <summary>The signed-in user may approve or reject it: Approve's right, a submitted requisition they didn't raise.</summary>
    public bool CanDecide => AreDetailsReady && !History.IsDirty && Status == RequisitionStatus.Submitted
        && _user.CanApprove(AccessArea.Requisitions) && _saved?.CreatedByUserId != _user.User?.Id;

    /// <summary>Whether the Approved column shows: while it's being decided, and once it's approved.</summary>
    public bool ShowsApproved => Status is not (RequisitionStatus.Draft or RequisitionStatus.Rejected);

    private DateOnly _requestedOn;

    public DateOnly? RequestedOnValue
    {
        get => _requestedOn;
        set
        {
            if (value is { } day && day != _requestedOn)
            {
                _requestedOn = day;
                RaisePropertyChanged();
            }
        }
    }

    private DateOnly _neededOn;

    public DateOnly? NeededOnValue
    {
        get => _neededOn;
        set
        {
            if (value is { } day && day != _neededOn)
            {
                _neededOn = day;
                RaisePropertyChanged();
            }
        }
    }

    private DepartmentDetail? _department;

    /// <summary>The department asking for it (Settings → Departments).</summary>
    public DepartmentDetail? Department { get => _department; set => RaiseAndSetIfChanged(ref _department, value); }

    /// <summary>The departments in use, and the requisition's own.</summary>
    public IEnumerable<DepartmentDetail> Departments => Choices.Departments.Where(d => d.IsActive || d.Id == Department?.Id);

    /// <summary>The Department picker: a name typed that isn't a department yet is offered as a new one.</summary>
    public CategoryPicker<DepartmentDetail> DepartmentPicker { get; }

    /// <summary>What's typed into the Department picker, which it settles as it's left (DepartmentPicker).</summary>
    public string DepartmentSearchText { get; set; } = string.Empty;

    /// <summary>Asks whether to add a department of the name typed, starting with it: the name to add, or null if cancelled.</summary>
    public Interaction<string, string?> PromptForNewDepartment { get; } = new();

    // A name typed that isn't a department in use: one out of use isn't added again but pointed to; any other is asked about.
    private async Task<string?> AskToAddDepartmentAsync(string typed)
    {
        if (Choices.Departments.FirstOrDefault(d => !d.IsActive && string.Equals(d.Name, typed, StringComparison.OrdinalIgnoreCase)) is { } retired)
        {
            ErrorMessage = $"{retired.Name} is out of use. Tick Active on it in Settings → Departments to raise requisitions for it again.";
            return null;
        }

        return await PromptForNewDepartment.Handle(typed);
    }

    private LocationDetail? _issueFrom;

    public LocationDetail? IssueFrom { get => _issueFrom; set => RaiseAndSetIfChanged(ref _issueFrom, value); }

    private string _remarks = string.Empty;

    public string Remarks { get => _remarks; set => RaiseAndSetIfChanged(ref _remarks, value ?? string.Empty); }

    public ObservableCollection<RequisitionLineRow> Lines { get; } = [];

    public Func<RequisitionLineRow> NewLine { get; }

    private RequisitionLineRow? _selectedLine;

    public RequisitionLineRow? SelectedLine { get => _selectedLine; set => RaiseAndSetIfChanged(ref _selectedLine, value); }

    public IReadOnlyList<UnitOfMeasureDetail> UnitsFor(RequisitionLineRow row) => row.Item is not { } item
        ? []
        : [.. new int?[] { item.IssuingUnitId, item.StandardUnitId, item.PurchasingUnitId }.OfType<int>().Distinct()
            .Select(id => Choices.Units.FirstOrDefault(u => u.Id == id)).OfType<UnitOfMeasureDetail>()];

    public IEnumerable<ReceivingItemChoice> ItemsFor(RequisitionLineRow row) => Choices.Items.Where(i => i.IsActive || i.Id == row.Item?.Id);

    /// <summary>What's been released against a line, in its own unit.</summary>
    public string ReleasedTextOf(RequisitionLineRow row) =>
        Status is RequisitionStatus.Approved or RequisitionStatus.PartlyReleased or RequisitionStatus.Released or RequisitionStatus.ClosedShort
        && row is { Item: { } item, Unit: { } unit } && ReceiptLineRow.FactorOf(item, unit.Id) is > 0m and var factor
            ? (row.Released / factor).ToString("#,0.####", CultureInfo.CurrentCulture)
            : string.Empty;

    public void Pick(RequisitionSummary requisition)
    {
        if (requisition.Id != SelectedId || EditingId != requisition.Id)
        {
            SelectedId = requisition.Id;
            AreDetailsReady = false;
            _picks.OnNext(requisition);
        }
    }

    private async Task LoadDetailsAsync(RequisitionSummary? requisition, CancellationToken cancellationToken)
    {
        if (requisition is null)
        {
            return;
        }

        var detail = await _queries.GetAsync(requisition.Id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        LoadIntoForm(detail);
    }

    private void LoadIntoForm(RequisitionDetail detail)
    {
        if (detail.Id != EditingId)
        {
            FormVersion++;
            IsReleasing = false;
        }

        _saved = detail;
        ApplyRestore(() =>
        {
            EditingId = detail.Id;
            SavedVersion = detail.UpdatedAt;
            Show(ToSnapshot(detail), detail.Lines);
        });
        AreDetailsReady = true;
        History.Clear();
        History.MarkClean();
        foreach (var name in SavedProperties)
        {
            RaisePropertyChanged(name);
        }
    }

    internal void StartNew()
    {
        ForgetRecordToOpen();
        if (_view.Form == this)
        {
            _view.List.EndNewRow();
        }

        History.Clear();
        FormVersion++;
        _saved = null;
        ApplyRestore(() =>
        {
            EditingId = 0;
            SavedVersion = null;
            SelectedId = null;
            Show(new RequisitionFormSnapshot(0, _view.Today, _view.Today, null, _user.StartingLocation(Choices.Locations)?.Id ?? 0, string.Empty, []), []);
        });
        AreDetailsReady = true;
        History.MarkClean();
        foreach (var name in SavedProperties)
        {
            RaisePropertyChanged(name);
        }
    }

    private static RequisitionFormSnapshot ToSnapshot(RequisitionDetail d) => new(
        d.Id, d.RequestedOn, d.NeededOn, d.DepartmentId, d.IssueFromLocationId, d.Remarks ?? string.Empty,
        [.. d.Lines.Select(l => new RequisitionLineSnapshot(l.Id, l.ItemId, l.UnitId, l.Quantity))]);

    private void Show(RequisitionFormSnapshot s, IReadOnlyList<RequisitionLineDetail> saved)
    {
        EditingId = s.EditingId;
        _requestedOn = s.RequestedOn;
        _neededOn = s.NeededOn;
        RaisePropertyChanged(nameof(RequestedOnValue));
        RaisePropertyChanged(nameof(NeededOnValue));
        Department = Choices.Departments.FirstOrDefault(d => d.Id == s.DepartmentId);
        IssueFrom = Choices.Locations.FirstOrDefault(l => l.Id == s.IssueFromLocationId);
        Remarks = s.Remarks;
        Lines.Clear();
        foreach (var line in s.Lines)
        {
            var stored = line.LineId == 0 ? null : saved.FirstOrDefault(l => l.Id == line.LineId);
            Lines.Add(Watched(new RequisitionLineRow
            {
                LineId = line.LineId,
                Released = stored?.ReleasedStandardQuantity ?? 0m,
                Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId),
                Unit = Choices.Units.FirstOrDefault(u => u.Id == line.UnitId),
                Quantity = line.Quantity,
                ApprovedQuantity = stored?.ApprovedQuantity ?? line.Quantity,
            }));
        }

        SelectedLine = null;
    }

    private RequisitionLineRow Watched(RequisitionLineRow row)
    {
        row.PropertyChanged += (_, e) => OnLineChanged(row, e);
        return row;
    }

    // A line's item picked starts it in its issuing unit; the approved quantity isn't the form's to save.
    private void OnLineChanged(RequisitionLineRow row, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RequisitionLineRow.ApprovedQuantity))
        {
            return;
        }

        if (!IsBusyApplying && e.PropertyName == nameof(RequisitionLineRow.Item) && row.Item is { } item)
        {
            row.Unit = Choices.Units.FirstOrDefault(u => u.Id == (item.IssuingUnitId ?? item.StandardUnitId));
        }

        History.RefreshDirty();
    }

    public RequisitionFormSnapshot Snapshot() => CaptureSnapshot();

    protected override RequisitionFormSnapshot CaptureSnapshot() =>
        new(EditingId, _requestedOn, _neededOn, Department?.Id, IssueFrom?.Id, Remarks, [.. Lines.Where(l => !l.IsBlank).Select(l => l.ToSnapshot())]);

    protected override void RestoreSnapshot(RequisitionFormSnapshot snapshot, RequisitionFormSnapshot? settledThen)
    {
        ErrorMessage = null;
        ApplyRestore(() => Show(snapshot, _saved?.Lines ?? []));
    }

    protected override bool CanRecordUndo => AreDetailsReady && !IsBusyApplying && (CanEditLines || EditingId == 0);

    protected override string UnsavedChangesName => _saved?.Number ?? "the new requisition";

    protected override Task SaveFormAsync() => SaveCommand.ExecuteAsync();

    protected override Task ReadListsAgainAsync() => LoadCommand.ExecuteAsync();

    protected override int ShowingRecordId => EditingId;

    protected override async Task RevertToSavedAsync()
    {
        if (EditingId != 0)
        {
            LoadIntoForm(await _queries.GetAsync(EditingId, CancellationToken.None));
        }
        else
        {
            StartNew();
        }
    }

    private RequisitionSaveRequest Request() => new(
        new RequisitionDetail(
            EditingId, null, Status, _requestedOn, _neededOn, Department?.Id ?? 0, IssueFrom?.Id ?? 0, string.IsNullOrWhiteSpace(Remarks) ? null : Remarks.Trim(),
            null, 0, null, null, null, null,
            [.. Lines.Where(l => !l.IsBlank).Select(l => new RequisitionLineDetail(l.LineId, l.Item?.Id ?? 0, l.Unit?.Id ?? 0, l.Quantity ?? 0m))]),
        SavedVersionToSend);

    private async Task SaveAsync()
    {
        if (!AreDetailsReady)
        {
            return;
        }

        await ShowSavedAsync(await _editor.SaveAsync(Request(), CancellationToken.None));
        SuccessMessage = "The requisition is saved.";
    }

    private async Task SubmitAsync()
    {
        await ShowSavedAsync(await _editor.SubmitAsync(Request(), CancellationToken.None));
        SuccessMessage = $"{Number} is submitted for approval.";
    }

    private async Task ApproveAsync()
    {
        await _editor.ApproveAsync(
            new RequisitionApproval(EditingId, SavedVersionToSend, [.. Lines.Where(l => l.LineId != 0).Select(l => new ApprovedLine(l.LineId, l.ApprovedQuantity ?? 0m))]),
            CancellationToken.None);
        await ShowSavedAsync(EditingId);
        SuccessMessage = $"{Number} is approved.";
    }

    private async Task AskedAsync(string title, string question, Func<string, Task> step)
    {
        if (await AskReason.Handle(new TextPromptRequest(title, "Reason", string.Empty, question)) is { } reason && reason.Trim().Length > 0)
        {
            await RunSafelyAsync(() => step(reason.Trim()));
        }
    }

    private async Task StepAsync(Func<RequisitionStep, CancellationToken, Task> take, string reason, string done)
    {
        await take(new RequisitionStep(EditingId, SavedVersionToSend, reason), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        SuccessMessage = $"{Number} is {done}.";
    }

    private async Task ShowSavedAsync(int id)
    {
        await LoadCommand.ExecuteAsync();
        var detail = await _queries.GetAsync(id, CancellationToken.None);
        SelectedId = id;
        LoadIntoForm(detail);
    }

    internal sealed class Load
    {
        public int? SelectedId { get; init; }

        public bool SavedSince { get; set; }
    }

    internal Load BeginLoad() => new() { SelectedId = SelectedId };

    internal void TakeLoad(Load load)
    {
        Department = Department is { } d ? Choices.Departments.FirstOrDefault(x => x.Id == d.Id) : null;
        IssueFrom = IssueFrom is { } l ? Choices.Locations.FirstOrDefault(x => x.Id == l.Id) : null;
        foreach (var row in Lines)
        {
            row.Item = row.Item is { } i ? Choices.Items.FirstOrDefault(x => x.Id == i.Id) : null;
            row.Unit = row.Unit is { } u ? Choices.Units.FirstOrDefault(x => x.Id == u.Id) : null;
        }

        var showing = _view.Summaries.FirstOrDefault(r => r.Id == load.SelectedId);
        load.SavedSince = showing is not null && showing.Id == EditingId && FollowSavedVersion(showing.UpdatedAt);
        RaisePropertyChanged(nameof(CanDecide));
    }

    internal async Task EndLoadAsync(Load load)
    {
        if (load.SavedSince && SelectedId is { } id)
        {
            LoadIntoForm(await _queries.GetAsync(id, CancellationToken.None));
        }

        OpenRecordAskedFor();
    }

    protected override int? FindRecordByName(string text) =>
        _view.Summaries.FirstOrDefault(r => string.Equals(r.Number, text.Trim(), StringComparison.OrdinalIgnoreCase))?.Id;

    protected override bool ReplacesShowing(int id) => id != SelectedId;

    protected override bool TrySelectRecord(int id)
    {
        if (_view.Summaries.FirstOrDefault(r => r.Id == id) is not { } requisition)
        {
            return false;
        }

        Pick(requisition);
        return true;
    }

    bool IRecordScreen.OpenByName(string text) => _view.OpenByName(text);

    public void Dispose() => _picks.Dispose();
}
