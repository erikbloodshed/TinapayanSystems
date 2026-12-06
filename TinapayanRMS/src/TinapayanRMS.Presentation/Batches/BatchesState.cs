using System.Globalization;
using System.Reactive;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.UseCases.Batches;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Batches;

/// <summary>
/// The Batches screen: every batch the products and made ingredients make (BatchRules.Group), and the one picked laid out
/// in its kits for as many batches as typed, to print as a kit sheet. A line moves to another kit here as on the screen it
/// lives on (<see cref="MoveAsync"/>), saved at once through to every stored line it stands for; the kits themselves are kept
/// in Settings → Kits.
/// </summary>
public sealed class BatchesState : ScreenState, IKitMoveScreen
{
    private readonly IBatchQueries _queries;
    private readonly IBatchKitEditor _editor;
    private readonly IReadOnlyList<IOpenForms> _views;
    private readonly Derived<IReadOnlyList<KitGroup<ScaledBatchLine>>> _scaled;
    private IReadOnlyList<Kit> _kits = [];

    // The picked batch's lines ticked for Move to, as the batch holds them: a line read again is another, so a read clears them.
    private readonly HashSet<BatchLine> _ticked = new(ReferenceEqualityComparer.Instance);

    /// <param name="views">The record views, whose forms a move mustn't save under while they hold unsaved changes.</param>
    public BatchesState(IBatchQueries queries, IBatchKitEditor editor, IEnumerable<IOpenForms> views, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _editor = editor;
        _views = [.. views];
        _scaled = new Derived<IReadOnlyList<KitGroup<ScaledBatchLine>>>(Scale, () => RaisePropertyChanged(nameof(ScaledKits)));
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(ReadAsync));
        PrintCommand = new ScreenCommand(
            () => RunSafelyAsync(async () => await ShowPrint.Handle(KitSheet.Of(SelectedBatch!, _kits, BatchCount!.Value, DateTime.Now))),
            () => SelectedBatch is not null && BatchCount > 0m);
        MoveCommand = new ScreenCommand(() => MoveAsync(TickedLines(), MoveTarget), () => _ticked.Count > 0);
    }

    /// <summary>Every batch, in the order BatchRules.Group gives them: by role, then sub-recipe, its plain batch first.</summary>
    public TableRows<Batch> Batches { get; } = [];

    private Batch? _selectedBatch;
    /// <summary>The batch the screen lays out; kept across loads by its key, else the first.</summary>
    public Batch? SelectedBatch
    {
        get => _selectedBatch;
        set
        {
            if (RaiseAndSetIfChanged(ref _selectedBatch, value))
            {
                ClearTicks();
                _scaled.Invalidate();
                RaisePropertyChanged(nameof(Warnings));
                PrintCommand.Refresh();
            }
        }
    }

    private decimal? _batchCount = 1m;
    /// <summary>How many batches the kits are for: 1 to start with, never saved.</summary>
    public decimal? BatchCount
    {
        get => _batchCount;
        set
        {
            if (RaiseAndSetIfChanged(ref _batchCount, value))
            {
                _scaled.Invalidate();
                PrintCommand.Refresh();
            }
        }
    }

    /// <summary>The picked batch's lines by kit, for <see cref="BatchCount"/> batches; none with no batch, or no count above 0.</summary>
    public IReadOnlyList<KitGroup<ScaledBatchLine>> ScaledKits => _scaled.Value;

    /// <summary>
    /// What to know about the picked batch's kits: each line its products put in different kits, the kit it goes in, and
    /// which picked which.
    /// </summary>
    public IReadOnlyList<string> Warnings => SelectedBatch is { } batch ? KitSheet.WarningsOf(batch, _kits) : [];

    /// <summary>What a kit is called: its name, or the batch's own, its sub-recipe's.</summary>
    public string KitNameOf(KitGroup<ScaledBatchLine> kit) => KitSheet.NameOf(kit.Kit, SelectedBatch);

    /// <summary>Runs whenever the screen is opened (ScreenBase), and as Settings closes over it, so kits renamed there show.</summary>
    public ScreenCommand LoadCommand { get; }

    /// <summary>Print Kit Sheet: the picked batch's kits for <see cref="BatchCount"/> batches, in the Print dialog (<see cref="ShowPrint"/>).</summary>
    public ScreenCommand PrintCommand { get; }

    /// <summary>Input: the kit sheet, which the screen shows in the Print dialog (PrintPreviews).</summary>
    public Interaction<TablePrintout, Unit> ShowPrint { get; } = new();

    /// <summary>The kits a line can go in, in their order; none of them is the batch's own.</summary>
    public IReadOnlyList<Kit> Kits => _kits;

    /// <summary>How many of the picked batch's lines are ticked, for Move to.</summary>
    public int TickedCount => _ticked.Count;

    /// <summary>Whether <paramref name="line"/> is ticked.</summary>
    public bool IsTicked(BatchLine line) => _ticked.Contains(line);

    /// <summary>Ticks <paramref name="line"/>, or unticks it.</summary>
    public void Tick(BatchLine line, bool ticked)
    {
        if (ticked ? _ticked.Add(line) : _ticked.Remove(line))
        {
            TicksChanged();
        }
    }

    /// <summary>Whether every line of <paramref name="kit"/> is ticked, as its heading's tick box shows.</summary>
    public bool IsKitTicked(KitGroup<ScaledBatchLine> kit) => kit.Lines.Count > 0 && kit.Lines.All(l => _ticked.Contains(l.Line));

    /// <summary>Ticks every line of <paramref name="kit"/>, or unticks them all: its heading's tick box.</summary>
    public void TickKit(KitGroup<ScaledBatchLine> kit, bool ticked)
    {
        var changed = false;
        foreach (var line in kit.Lines)
        {
            changed |= ticked ? _ticked.Add(line.Line) : _ticked.Remove(line.Line);
        }

        if (changed)
        {
            TicksChanged();
        }
    }

    private Kit? _moveTarget;
    /// <summary>The kit Move puts the ticked lines in; null for the batch's own.</summary>
    public Kit? MoveTarget
    {
        get => _moveTarget;
        set => RaiseAndSetIfChanged(ref _moveTarget, value);
    }

    /// <summary>Move: the ticked lines into <see cref="MoveTarget"/>, as one move (<see cref="MoveAsync"/>); not with none ticked.</summary>
    public ScreenCommand MoveCommand { get; }

    /// <inheritdoc/>
    public string? PickMoveTarget(string name)
    {
        if (SelectedBatch is not { } batch)
        {
            return "Pick a batch first.";
        }

        var kit = KitMoves.Named(name, _kits, batch, out var error);
        if (error is null)
        {
            MoveTarget = kit;
        }

        return error;
    }

    /// <summary>
    /// Puts <paramref name="lines"/> of the batch picked in <paramref name="kit"/>, null for the batch's own, saved at once
    /// (IBatchKitEditor), then reads the batches again and says what moved. Lines in it already are left out. Refused while a
    /// form holds a record they're part of with unsaved changes; asks first when a line is one every use of the batch puts in,
    /// which moves for all of them. Refused over lines saved since Batches read them, after which it reads them again.
    /// </summary>
    public Task MoveAsync(IReadOnlyList<BatchLine> lines, Kit? kit) => RunSafelyAsync(async () =>
    {
        if (SelectedBatch is not { } batch || lines.Where(l => !KitMoves.IsIn(l, kit?.Id)).ToList() is not { Count: > 0 } moving)
        {
            return;
        }

        if (KitMoves.HeldUnsaved(_views, moving.SelectMany(l => l.Targets).SelectMany(t => t.Records).ToHashSet()) is { } held)
        {
            throw new BusinessRuleException(held);
        }

        List<BatchLine> shared = [.. moving.Where(l => l.Targets.Count > 1)];
        if (shared.Count > 0 && !await ConfirmDelete.Handle(KitMoves.Question(shared, kit, batch)))
        {
            return;
        }

        await _editor.PutInKitAsync(moving, kit?.Id, CancellationToken.None);
        var said = KitMoves.Said(moving, kit, batch, Batches, _kits);
        await ReadAsync();
        LastMoved = moving;
        SuccessMessage = said;
    });

    private IReadOnlyList<BatchLine> _lastMoved = [];
    /// <summary>
    /// The lines the last move moved, as read before it (their stored lines are the same read again): the page puts the
    /// cursor back on the first in its new kit, as the line it was on went from under it.
    /// </summary>
    public IReadOnlyList<BatchLine> LastMoved
    {
        get => _lastMoved;
        private set => RaiseAndSetIfChanged(ref _lastMoved, value);
    }

    /// <summary>A number of batches as the screen and the sheet write it: "3", "1.5".</summary>
    public static string CountText(decimal count) => count.ToString("#,0.##", CultureInfo.CurrentCulture);

    /// <summary>A move refused over lines saved since Batches read them shows them as they are now before it says so.</summary>
    protected override async Task<Exception> OnActionFailedAsync(Exception failure)
    {
        if (failure is SavedSinceException)
        {
            await LoadCommand.ExecuteAsync();
        }

        return failure;
    }

    private async Task ReadAsync() => TakeLoad(await _queries.ReadAsync(CancellationToken.None));

    // The ticked lines in the batch's order, so a move's message lists them as the batch does.
    private List<BatchLine> TickedLines() => SelectedBatch is { } batch ? [.. batch.Lines.Where(_ticked.Contains)] : [];

    private void TicksChanged()
    {
        RaisePropertyChanged(nameof(TickedCount));
        MoveCommand.Refresh();
    }

    private void ClearTicks()
    {
        if (_ticked.Count > 0)
        {
            _ticked.Clear();
            TicksChanged();
        }
    }

    private void TakeLoad(BatchesRead read)
    {
        ClearTicks();
        _kits = read.Kits;
        if (_moveTarget is { } target)
        {
            // The kit Move puts lines in, as read again (renamed in Settings, say); the batch's own, which the picker shows, when it's gone.
            MoveTarget = _kits.FirstOrDefault(k => k.Id == target.Id);
        }

        var key = SelectedBatch?.Key;
        Batches.ReplaceWith(read.Batches);

        // The same batch as before, read again; or the first, when it's gone or none was picked. Picked from the list as it
        // holds them, which keeps its own rows when the ones read are the same.
        var picked = Batches.FirstOrDefault(b => b.Key == key) ?? (Batches.Count > 0 ? Batches[0] : null);
        if (ReferenceEquals(picked, SelectedBatch))
        {
            return;
        }

        _selectedBatch = null;
        SelectedBatch = picked;
    }

    private IReadOnlyList<KitGroup<ScaledBatchLine>> Scale() =>
        SelectedBatch is { } batch && BatchCount is > 0m and var count ? BatchRules.Scaled(batch, _kits, count) : [];
}
