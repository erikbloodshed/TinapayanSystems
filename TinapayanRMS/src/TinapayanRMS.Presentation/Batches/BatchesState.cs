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
public sealed class BatchesState : ScreenState
{
    private readonly IBatchQueries _queries;
    private readonly IBatchKitEditor _editor;
    private readonly IReadOnlyList<IOpenForms> _views;
    private readonly Derived<IReadOnlyList<KitGroup<ScaledBatchLine>>> _scaled;
    private IReadOnlyList<Kit> _kits = [];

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
        SuccessMessage = said;
    });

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

    private void TakeLoad(BatchesRead read)
    {
        _kits = read.Kits;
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
