using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanBMS.Presentation.Packs;

/// <summary>
/// The Packs screen: the weighed packs by mix, those on hand by default, the expired and the due soon marked, each mix's
/// complete batches counted. A pack on hand is used (alone or with the rest of its batch) or thrown away with a reason;
/// Undo puts back the last of those, and Put Back any pack picked that's no longer on hand. Each change is checked against
/// the pack as the list read it, so one made over another PC's change is refused (PackRepository.SetStatusAsync). As the
/// WPF app's Packs screen, in TinapayanRMS's window: Find opens a pack by its number at its address (packs/41).
/// </summary>
public sealed class PacksState : ScreenState, IRecordOpener, IDisposable
{
    private readonly IPackRepository _packs;
    private readonly IRecipeCopyRepository _recipes;
    private readonly TimeProvider _clock;
    private readonly Subject<StatusOption> _statusPicks = new();
    private readonly Subject<PackRow?> _packPicks = new();

    /// <summary>Every pack of each mix the status shows, as last read: a batch is complete only while none of its packs was used or thrown away.</summary>
    private IReadOnlyList<Pack> _all = [];

    /// <summary>The packs the last Use, Use Batch or Discard changed, as they were saved: what Undo puts back on hand.</summary>
    private IReadOnlyList<(int Id, uint Version)> _lastChange = [];

    /// <summary>Each mix's recipe fingerprint in the copy now, by RMS's id: what a pack weighed to another recipe is told by.</summary>
    private IReadOnlyDictionary<int, string> _fingerprints = new Dictionary<int, string>();

    /// <summary>A pack an address asked for before the packs were read: the end of the next read picks it.</summary>
    private int? _packToOpen;

    public PacksState(IPackRepository packs, IRecipeCopyRepository recipes, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _packs = packs;
        _recipes = recipes;
        _clock = clock;
        _selectedStatus = Statuses[0];
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(() => ReadAsync(SelectedPack?.Id)));
        UseCommand = new ScreenCommand(() => RunSafelyAsync(() => CloseAsync(PackStatus.Used, wholeBatch: false)), () => SelectedPack is { IsOnHand: true });
        UseBatchCommand = new ScreenCommand(() => RunSafelyAsync(() => CloseAsync(PackStatus.Used, wholeBatch: true)), () => SelectedPack is { IsOnHand: true });
        DiscardCommand = new ScreenCommand(() => RunSafelyAsync(() => CloseAsync(PackStatus.Discarded, wholeBatch: false)), () => SelectedPack is { IsOnHand: true });
        PutBackCommand = new ScreenCommand(() => RunSafelyAsync(PutBackAsync), () => SelectedPack is { IsOnHand: false });
        UndoCommand = new ScreenCommand(() => RunSafelyAsync(UndoAsync), () => CanUndo);
        // Another status reads its packs, keeping the pack picked when it shows it, and its lines with it.
        LoadLatest(_statusPicks, (_, _) => ReadAsync(SelectedPack?.Id));
        LoadLatest(_packPicks, LoadLinesAsync);
    }

    public IReadOnlyList<StatusOption> Statuses { get; } =
    [
        new(PackStatus.OnHand, "On hand"),
        new(PackStatus.Used, "Used"),
        new(PackStatus.Discarded, "Thrown away"),
        new(null, "All"),
    ];

    private StatusOption _selectedStatus;

    /// <summary>Which packs show: <see cref="ShowStatus"/> changes it.</summary>
    public StatusOption SelectedStatus
    {
        get => _selectedStatus;
        private set => RaiseAndSetIfChanged(ref _selectedStatus, value);
    }

    private IReadOnlyList<PackSection> _sections = [];

    /// <summary>The packs shown, under their mixes, the mixes by name and each mix's packs as the repository orders them.</summary>
    public IReadOnlyList<PackSection> Sections
    {
        get => _sections;
        private set => RaiseAndSetIfChanged(ref _sections, value);
    }

    /// <summary>Every pack shown, one mix after another, as <see cref="Sections"/> lists them.</summary>
    public IReadOnlyList<PackRow> Packs => [.. Sections.SelectMany(s => s.Rows)];

    private PackRow? _selectedPack;

    /// <summary>The pack picked: <see cref="Pick"/> picks it, and reads what it was weighed with.</summary>
    public PackRow? SelectedPack
    {
        get => _selectedPack;
        private set => RaiseAndSetIfChanged(ref _selectedPack, value);
    }

    private IReadOnlyList<PackLine> _lines = [];

    /// <summary>What the picked pack was weighed with.</summary>
    public IReadOnlyList<PackLine> Lines
    {
        get => _lines;
        private set => RaiseAndSetIfChanged(ref _lines, value);
    }

    private string? _mixChangeNote;

    /// <summary>
    /// For a pack on hand weighed to a recipe RMS has changed since (MixFingerprints.ChangeOf), what to check before it's used;
    /// null otherwise.
    /// </summary>
    public string? MixChangeNote
    {
        get => _mixChangeNote;
        private set => RaiseAndSetIfChanged(ref _mixChangeNote, value);
    }

    private string _summary = string.Empty;

    /// <summary>"34 on hand · 3 expired · 5 due soon".</summary>
    public string Summary
    {
        get => _summary;
        private set => RaiseAndSetIfChanged(ref _summary, value);
    }

    private string _discardReason = string.Empty;

    /// <summary>Why the picked pack is being thrown away: required by Discard.</summary>
    public string DiscardReason
    {
        get => _discardReason;
        set => RaiseAndSetIfChanged(ref _discardReason, value ?? string.Empty);
    }

    private bool _canUndo;

    /// <summary>The last Use, Use Batch or Discard can be undone.</summary>
    public bool CanUndo
    {
        get => _canUndo;
        private set => RaiseAndSetIfChanged(ref _canUndo, value);
    }

    /// <summary>Reads the packs again, keeping the one picked: each time the screen opens, and after a sync.</summary>
    public ScreenCommand LoadCommand { get; }

    /// <summary>Marks the picked pack used.</summary>
    public ScreenCommand UseCommand { get; }

    /// <summary>Marks the picked pack used, with every other pack of its batch still on hand.</summary>
    public ScreenCommand UseBatchCommand { get; }

    /// <summary>Marks the picked pack thrown away, for <see cref="DiscardReason"/>.</summary>
    public ScreenCommand DiscardCommand { get; }

    /// <summary>Puts the picked pack, used or thrown away, back on hand.</summary>
    public ScreenCommand PutBackCommand { get; }

    /// <summary>Puts the packs the last Use, Use Batch or Discard changed back on hand.</summary>
    public ScreenCommand UndoCommand { get; }

    /// <summary>The user picks which packs show: they're read for it, the pack picked kept if it's among them.</summary>
    public void ShowStatus(StatusOption status)
    {
        if (status != SelectedStatus)
        {
            SelectedStatus = status;
            _statusPicks.OnNext(status);
        }
    }

    /// <summary>The user picks a pack in the list: its details show, and what it was weighed with is read.</summary>
    public void Pick(PackRow? pack)
    {
        if (pack?.Id != SelectedPack?.Id || pack is null)
        {
            SelectedPack = pack;
            _packPicks.OnNext(pack);
        }
    }

    /// <summary>
    /// IRecordOpener: the pack in the screen's address (Find), picked as a click picks it. One the status hides shows with
    /// every pack (All), so a used or thrown-away pack is found too.
    /// </summary>
    public void OpenRecord(int id)
    {
        if (Packs.FirstOrDefault(p => p.Id == id) is { } shown)
        {
            Pick(shown);
            return;
        }

        SelectedStatus = Statuses[^1];
        _packToOpen = id;
        _statusPicks.OnNext(SelectedStatus);
    }

    /// <summary>IRecordOpener: the pack in the address the screen opened at, picked once the packs are read.</summary>
    public void OpenRecordOnLoad(int id) => _packToOpen = id;

    private async Task ReadAsync(int? selectId)
    {
        _fingerprints = await _recipes.GetMixFingerprintsAsync(CancellationToken.None);
        _all = await _packs.GetShelfAsync(SelectedStatus.Status, CancellationToken.None);
        if (_packToOpen is { } asked)
        {
            _packToOpen = null;
            if (_all.All(p => p.Id != asked) && SelectedStatus.Status is not null)
            {
                // A pack the status hides: every pack is read for it.
                SelectedStatus = Statuses[^1];
                _all = await _packs.GetShelfAsync(null, CancellationToken.None);
            }

            selectId = asked;
        }

        ShowPacks(selectId);
        await LoadLinesAsync(SelectedPack, CancellationToken.None);
    }

    /// <summary>The packs the status picked lets through, under their mixes, picking <paramref name="selectId"/>'s.</summary>
    private void ShowPacks(int? selectId)
    {
        var now = _clock.GetLocalNow().DateTime;
        var shown = _all.Where(p => SelectedStatus.Status is not { } status || p.Status == status).ToList();
        var mixes = shown.Select(p => p.MixName).Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var batchesOf = _all.GroupBy(p => (p.PrepSessionId, p.RmsSubAssemblyId, p.MixName)).ToDictionary(g => g.Key, g => g.Max(p => p.BatchNumber));
        ApplyRefresh(() =>
        {
            Sections =
            [
                .. mixes.Select(mix =>
                {
                    var packs = shown.Where(p => p.MixName == mix).ToList();
                    return new PackSection(
                        mix,
                        SectionTitle(mix, packs.Count),
                        packs.Select(p => new PackRow(p, batchesOf[(p.PrepSessionId, p.RmsSubAssemblyId, p.MixName)], PackRules.UrgencyOf(p, now))));
                }),
            ];
            RaisePropertyChanged(nameof(Packs));
            SelectedPack = Packs.FirstOrDefault(p => p.Id == selectId);
        });
        var onHand = _all.Where(p => p.Status == PackStatus.OnHand).ToList();
        var expired = onHand.Count(p => PackRules.UrgencyOf(p, now) == PackUrgency.Expired);
        var dueSoon = onHand.Count(p => PackRules.UrgencyOf(p, now) == PackUrgency.DueSoon);
        Summary = string.Create(CultureInfo.CurrentCulture, $"{onHand.Count:#,0} on hand · {expired:#,0} expired · {dueSoon:#,0} due soon");
    }

    /// <summary>"Pandesal Dough · 2½ batches complete · 7 packs", the complete batches counted over every pack of the mix.</summary>
    private string SectionTitle(string mix, int shown)
    {
        var complete = PackRules.CompleteBatches(_all.Where(p => p.MixName == mix));
        var batches = complete == 0m ? "no complete batch" : $"{BatchText.Of(complete)} complete";
        return $"{mix} · {batches} · {shown} {(shown == 1 ? "pack" : "packs")}";
    }

    private async Task LoadLinesAsync(PackRow? pack, CancellationToken cancellationToken)
    {
        MixChangeNote = pack is { IsOnHand: true }
            ? MixFingerprints.ChangeOf(pack.Pack.RecipeFingerprint, pack.Pack.RmsSubAssemblyId is { } mix ? _fingerprints.GetValueOrDefault(mix) : null)
            : null;
        var lines = pack is null ? [] : await _packs.GetLinesAsync(pack.Id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Lines = lines;
    }

    /// <summary>
    /// Marks the picked pack used or thrown away, or with <paramref name="wholeBatch"/> every pack of its batch still on
    /// hand. Each pack is its own change: one refused (changed on another PC) stops the rest, and the list is read again
    /// either way, so it shows what was saved.
    /// </summary>
    private async Task CloseAsync(PackStatus status, bool wholeBatch)
    {
        if (SelectedPack is not { IsOnHand: true } selected)
        {
            return;
        }

        var reason = status == PackStatus.Discarded ? PackRules.DiscardReason(DiscardReason) : null;
        var targets = wholeBatch
            ? Packs.Where(p => p.IsOnHand && p.Pack.PrepSessionId == selected.Pack.PrepSessionId && p.Pack.RmsSubAssemblyId == selected.Pack.RmsSubAssemblyId
                && p.MixName == selected.MixName && p.Pack.BatchNumber == selected.Pack.BatchNumber).ToList()
            : [selected];
        List<(int Id, uint Version)> changed = [];
        try
        {
            foreach (var pack in targets)
            {
                changed.Add((pack.Id, await _packs.SetStatusAsync(pack.Id, pack.Version, status, reason, CancellationToken.None)));
            }
        }
        finally
        {
            _lastChange = changed;
            CanUndo = changed.Count > 0;
            await ReadAsync(selected.Id);
        }

        DiscardReason = string.Empty;
        var numbers = string.Join(", ", changed.Select(c => $"#{c.Id}"));
        SuccessMessage = (status, wholeBatch) switch
        {
            (PackStatus.Discarded, _) => $"{numbers} was thrown away. Undo puts it back.",
            (_, true) => $"Batch {selected.Pack.BatchNumber} of {selected.MixName} was used: {numbers}. Undo puts {(changed.Count == 1 ? "it" : "them")} back.",
            _ => $"{numbers} was used. Undo puts it back.",
        };
    }

    private async Task PutBackAsync()
    {
        if (SelectedPack is not { IsOnHand: false } selected)
        {
            return;
        }

        await _packs.SetStatusAsync(selected.Id, selected.Version, PackStatus.OnHand, null, CancellationToken.None);
        _lastChange = [];
        CanUndo = false;
        await ReadAsync(selected.Id);
        SuccessMessage = $"{selected.Number} is on hand again.";
    }

    private async Task UndoAsync()
    {
        var undone = _lastChange;
        _lastChange = [];
        CanUndo = false;
        try
        {
            foreach (var (id, version) in undone)
            {
                await _packs.SetStatusAsync(id, version, PackStatus.OnHand, null, CancellationToken.None);
            }
        }
        finally
        {
            await ReadAsync(SelectedPack?.Id ?? (undone.Count > 0 ? undone[0].Id : null));
        }

        var numbers = string.Join(", ", undone.Select(c => $"#{c.Id}"));
        SuccessMessage = undone.Count == 1 ? $"{numbers} is on hand again." : $"{numbers} are on hand again.";
    }

    public void Dispose()
    {
        _statusPicks.Dispose();
        _packPicks.Dispose();
    }
}
