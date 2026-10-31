using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive.Linq;
using ReactiveUI;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;
using ILogger = Serilog.ILogger;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>A choice of which packs the Packs screen shows: those on hand, used, thrown away, or all.</summary>
public sealed record StatusOption(PackStatus? Status, string Label);

/// <summary>
/// The Packs screen: the weighed packs by mix, those on hand by default, the expired and the due soon marked, each mix's
/// complete batches counted. A pack on hand is used (alone or with the rest of its batch) or thrown away with a reason;
/// Undo puts back the last of those, and Put Back any pack picked that's no longer on hand. Each change is checked against
/// the pack as the list read it, so one made over another PC's change is refused (PackRepository.SetStatusAsync).
/// </summary>
public sealed class PacksViewModel : ViewModelBase
{
    private readonly IPackRepository _packs;
    private readonly TimeProvider _clock;

    // Every pack, as last read: a batch is complete only while none of its packs was used or thrown away.
    private IReadOnlyList<Pack> _all = [];

    // The packs the last Use, Use Batch or Discard changed, as they were saved: what Undo puts back on hand.
    private IReadOnlyList<(int Id, uint Version)> _lastChange = [];

    public PacksViewModel(IPackRepository packs, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _packs = packs;
        _clock = clock;
        _selectedStatus = Statuses[0];

        LoadCommand = ReactiveCommand.CreateFromTask(() => LoadSafelyAsync(() => ReadAsync(SelectedPack?.Id)));
        var onHand = this.WhenAnyValue(vm => vm.SelectedPack).Select(pack => pack is { IsOnHand: true });
        UseCommand = ReactiveCommand.CreateFromTask(() => RunSafelyAsync(() => CloseAsync(PackStatus.Used, wholeBatch: false)), onHand);
        UseBatchCommand = ReactiveCommand.CreateFromTask(() => RunSafelyAsync(() => CloseAsync(PackStatus.Used, wholeBatch: true)), onHand);
        DiscardCommand = ReactiveCommand.CreateFromTask(() => RunSafelyAsync(() => CloseAsync(PackStatus.Discarded, wholeBatch: false)), onHand);
        PutBackCommand = ReactiveCommand.CreateFromTask(
            () => RunSafelyAsync(PutBackAsync), this.WhenAnyValue(vm => vm.SelectedPack).Select(pack => pack is { IsOnHand: false }));
        UndoCommand = ReactiveCommand.CreateFromTask(() => RunSafelyAsync(UndoAsync), this.WhenAnyValue(vm => vm.CanUndo));

        // Another status reads its packs (GetShelfAsync), keeping the pack picked when it shows it, and its lines with it;
        // otherwise neither stays.
        LoadLatest(this.WhenAnyValue(vm => vm.SelectedStatus).Skip(1), async (_, _) =>
        {
            await ReadAsync(SelectedPack?.Id);
            if (SelectedPack is null)
            {
                Lines.Clear();
            }
        });
        LoadLatest(this.WhenAnyValue(vm => vm.SelectedPack).Where(_ => !IsBusyApplying), LoadLinesAsync);
    }

    public IReadOnlyList<StatusOption> Statuses { get; } =
    [
        new(PackStatus.OnHand, "On hand"),
        new(PackStatus.Used, "Used"),
        new(PackStatus.Discarded, "Thrown away"),
        new(null, "All"),
    ];

    private StatusOption _selectedStatus;
    public StatusOption SelectedStatus
    {
        get => _selectedStatus;
        set => this.RaiseAndSetIfChanged(ref _selectedStatus, value);
    }

    /// <summary>The packs shown, under their mix, the mixes by name and each mix's packs as the repository orders them.</summary>
    public ObservableCollection<PackRow> Packs { get; } = [];

    private PackRow? _selectedPack;
    public PackRow? SelectedPack
    {
        get => _selectedPack;
        set => this.RaiseAndSetIfChanged(ref _selectedPack, value);
    }

    /// <summary>What the selected pack was weighed with.</summary>
    public ObservableCollection<PackLine> Lines { get; } = [];

    private string _summary = string.Empty;
    /// <summary>"34 on hand · 3 expired · 5 due soon".</summary>
    public string Summary
    {
        get => _summary;
        private set => this.RaiseAndSetIfChanged(ref _summary, value);
    }

    private string _discardReason = string.Empty;
    /// <summary>Why the selected pack is being thrown away: required by Discard.</summary>
    public string DiscardReason
    {
        get => _discardReason;
        set => this.RaiseAndSetIfChanged(ref _discardReason, value);
    }

    private bool _canUndo;
    public bool CanUndo
    {
        get => _canUndo;
        private set => this.RaiseAndSetIfChanged(ref _canUndo, value);
    }

    /// <summary>Reads every pack again, keeping the one picked.</summary>
    public ReactiveCommand<RxVoid, RxVoid> LoadCommand { get; }

    /// <summary>Marks the selected pack used.</summary>
    public ReactiveCommand<RxVoid, RxVoid> UseCommand { get; }

    /// <summary>Marks the selected pack used, with every other pack of its batch still on hand.</summary>
    public ReactiveCommand<RxVoid, RxVoid> UseBatchCommand { get; }

    /// <summary>Marks the selected pack thrown away, for <see cref="DiscardReason"/>.</summary>
    public ReactiveCommand<RxVoid, RxVoid> DiscardCommand { get; }

    /// <summary>Puts the selected pack, used or thrown away, back on hand.</summary>
    public ReactiveCommand<RxVoid, RxVoid> PutBackCommand { get; }

    /// <summary>Puts the packs the last Use, Use Batch or Discard changed back on hand.</summary>
    public ReactiveCommand<RxVoid, RxVoid> UndoCommand { get; }

    private async Task ReadAsync(int? selectId)
    {
        _all = await _packs.GetShelfAsync(SelectedStatus.Status, CancellationToken.None);
        ShowPacks(selectId);
        await LoadLinesAsync(SelectedPack, CancellationToken.None);
    }

    /// <summary>The packs the status picked lets through, under their mixes, selecting <paramref name="selectId"/>'s.</summary>
    private void ShowPacks(int? selectId)
    {
        var now = _clock.GetLocalNow().DateTime;
        var shown = _all.Where(p => SelectedStatus.Status is not { } status || p.Status == status).ToList();
        var mixes = shown.Select(p => p.MixName).Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var batchesOf = _all.GroupBy(p => (p.PrepSessionId, p.RmsSubAssemblyId, p.MixName)).ToDictionary(g => g.Key, g => g.Max(p => p.BatchNumber));
        var sections = mixes.ToDictionary(m => m, m => Section(mixes.IndexOf(m), m, shown.Count(p => p.MixName == m)));

        ApplyRefresh(() =>
        {
            Packs.Clear();
            foreach (var pack in shown.OrderBy(p => mixes.IndexOf(p.MixName)))
            {
                Packs.Add(new PackRow(pack, sections[pack.MixName], batchesOf[(pack.PrepSessionId, pack.RmsSubAssemblyId, pack.MixName)], PackRules.UrgencyOf(pack, now)));
            }

            SelectedPack = Packs.FirstOrDefault(p => p.Id == selectId);
        });

        var onHand = _all.Where(p => p.Status == PackStatus.OnHand).ToList();
        var expired = onHand.Count(p => PackRules.UrgencyOf(p, now) == PackUrgency.Expired);
        var dueSoon = onHand.Count(p => PackRules.UrgencyOf(p, now) == PackUrgency.DueSoon);
        Summary = string.Create(CultureInfo.CurrentCulture, $"{onHand.Count:#,0} on hand · {expired:#,0} expired · {dueSoon:#,0} due soon");
    }

    /// <summary>"Pandesal Dough · 2½ batches complete · 7 packs", the complete batches counted over every pack of the mix.</summary>
    private ListSection Section(int order, string mix, int shown)
    {
        var complete = PackRules.CompleteBatches(_all.Where(p => p.MixName == mix));
        var batches = complete == 0m ? "no complete batch" : $"{BatchText.Of(complete)} complete";
        return new ListSection(order, $"{mix} · {batches} · {shown} {(shown == 1 ? "pack" : "packs")}");
    }

    private async Task LoadLinesAsync(PackRow? pack, CancellationToken cancellationToken)
    {
        var lines = pack is null ? [] : await _packs.GetLinesAsync(pack.Id, cancellationToken);
        Lines.Clear();
        foreach (var line in lines)
        {
            Lines.Add(line);
        }
    }

    /// <summary>
    /// Marks the selected pack used or thrown away, or with <paramref name="wholeBatch"/> every pack of its batch still on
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
}
