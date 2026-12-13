using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Rms;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Items;

/// <summary>A TinapayanRMS raw material in the import's list, ticked to bring it in.</summary>
public sealed class RmsMaterialRow(RmsMaterialChoice material) : ObservableRow
{
    public RmsMaterialChoice Material { get; } = material;

    private bool _isPicked;

    public bool IsPicked { get => _isPicked; set => RaiseAndSetIfChanged(ref _isPicked, value && Material.ItemId is null); }
}

/// <summary>
/// Items → Import from TinapayanRMS (docs/adr/0020): RMS's raw materials, those not yet brought in ticked to make an item
/// each, in kilograms for an ingredient RMS keeps in grams, and bought in its buy unit.
/// </summary>
public sealed class RmsImportState : ScreenState
{
    private readonly IRmsItemImport _import;

    public RmsImportState(IRmsItemImport import, ILogger logger)
        : base(logger)
    {
        _import = import;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        ImportCommand = new ScreenCommand(() => RunSafelyAsync(ImportAsync), () => Rows.Any(r => r.IsPicked));
        PickAllCommand = ScreenCommand.Of(() =>
        {
            foreach (var row in Listed)
            {
                row.IsPicked = true;
            }
        });
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand ImportCommand { get; }

    public ScreenCommand PickAllCommand { get; }

    private IReadOnlyList<RmsMaterialRow> _rows = [];

    public IReadOnlyList<RmsMaterialRow> Rows { get => _rows; private set => RaiseAndSetIfChanged(ref _rows, value); }

    private bool _showBroughtIn;

    /// <summary>Whether the list shows the materials already brought in too.</summary>
    public bool ShowBroughtIn { get => _showBroughtIn; set => RaiseAndSetIfChanged(ref _showBroughtIn, value); }

    public IEnumerable<RmsMaterialRow> Listed => Rows.Where(r => ShowBroughtIn || r.Material.ItemId is null);

    private Choice? _category;

    /// <summary>The category the new items are filed in; their codes follow its code format.</summary>
    public Choice? Category { get => _category; set => RaiseAndSetIfChanged(ref _category, value); }

    private IReadOnlyList<string> _skipped = [];

    /// <summary>What the last import passed over, each with why.</summary>
    public IReadOnlyList<string> Skipped { get => _skipped; private set => RaiseAndSetIfChanged(ref _skipped, value); }

    private async Task LoadAsync() => Rows = [.. (await _import.ListAsync(CancellationToken.None)).Select(m => new RmsMaterialRow(m))];

    private async Task ImportAsync()
    {
        var result = await _import.ImportAsync(new RmsImportRequest([.. Rows.Where(r => r.IsPicked).Select(r => r.Material.Id)], Category?.Id), CancellationToken.None);
        Skipped = result.Skipped;
        await LoadAsync();
        SuccessMessage = result.Imported == 1 ? "1 item brought in." : $"{result.Imported} items brought in.";
    }
}
