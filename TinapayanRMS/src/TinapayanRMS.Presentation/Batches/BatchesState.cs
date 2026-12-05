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
/// in its kits for as many batches as typed, to print as a kit sheet. It only reads: a kit is picked on a recipe's lines,
/// on Sub-Recipes and Products, and the kits are kept in Settings → Kits.
/// </summary>
public sealed class BatchesState : ScreenState
{
    private readonly IBatchQueries _queries;
    private readonly Derived<IReadOnlyList<KitGroup<ScaledBatchLine>>> _scaled;
    private IReadOnlyList<Kit> _kits = [];

    public BatchesState(IBatchQueries queries, ILogger logger)
        : base(logger)
    {
        _queries = queries;
        _scaled = new Derived<IReadOnlyList<KitGroup<ScaledBatchLine>>>(Scale, () => RaisePropertyChanged(nameof(ScaledKits)));
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(async () => TakeLoad(await _queries.ReadAsync(CancellationToken.None))));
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

    /// <summary>A number of batches as the screen and the sheet write it: "3", "1.5".</summary>
    public static string CountText(decimal count) => count.ToString("#,0.##", CultureInfo.CurrentCulture);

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
