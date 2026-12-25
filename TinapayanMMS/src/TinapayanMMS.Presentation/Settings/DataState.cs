using System.Reactive;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.UseCases.Data;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>A CSV file to save: the name it's offered under, and its text.</summary>
public sealed record CsvFile(string FileName, string Text);

/// <summary>
/// Settings → Import and Export, an administrator's: items, suppliers and stock as CSV files, out and in (IDataTransfer). An import
/// says what it added and updated, and lists each line it refused with why.
/// </summary>
public sealed class DataState : ScreenState
{
    private readonly IDataTransfer _transfer;
    private readonly TimeProvider _clock;

    // The opening stock file's, until the server has answered for one: sent again, the file or another in its place, it isn't
    // posted twice unsaid (docs/adr/0054). The other files' records go by their names, so they need none.
    private Guid? _stockKey;

    public DataState(IDataTransfer transfer, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _transfer = transfer;
        _clock = clock;
        ExportCommand = new ScreenCommand<DataKind>(ExportAsync);
        ImportCommand = new ScreenCommand<DataKind>(ImportAsync);
    }

    public ScreenCommand<DataKind> ExportCommand { get; }

    public ScreenCommand<DataKind> ImportCommand { get; }

    /// <summary>Input: the file to save. Output: where it went, or null when the user cancelled.</summary>
    public Interaction<CsvFile, string?> SaveFile { get; } = new();

    /// <summary>Output: the text of the CSV file picked, or null when the user cancelled.</summary>
    public Interaction<Unit, string?> OpenFile { get; } = new();

    private IReadOnlyList<string> _problems = [];

    /// <summary>The lines the last import refused, each with its number and why.</summary>
    public IReadOnlyList<string> Problems
    {
        get => _problems;
        private set => RaiseAndSetIfChanged(ref _problems, value);
    }

    public static string TitleOf(DataKind kind) => kind switch
    {
        DataKind.Items => "Items",
        DataKind.Suppliers => "Suppliers",
        DataKind.Catalog => "Supplier Catalogs",
        _ => "Stock",
    };

    private Task ExportAsync(DataKind kind) => RunSafelyAsync(async () =>
    {
        var csv = await _transfer.ExportAsync(kind, CancellationToken.None);
        var path = await SaveFile.Handle(new CsvFile($"{TitleOf(kind)} {_clock.GetLocalNow():yyyy-MM-dd}.csv", csv.Text));
        if (path is not null)
        {
            SuccessMessage = $"Saved {Path.GetFileName(path)} in {Path.GetDirectoryName(path)}.";
        }
    });

    private Task ImportAsync(DataKind kind) => RunSafelyAsync(async () =>
    {
        Problems = [];
        if (await OpenFile.Handle(Unit.Default) is not { } text)
        {
            return;
        }

        var result = kind == DataKind.Stock ? await ImportStockAsync(text) : await _transfer.ImportAsync(new DataImportRequest(kind, text), CancellationToken.None);
        Problems = result.Problems;
        var done = result.FormNumber is { } number
            ? $"Posted {Count(result.Added, "line")} of opening stock as {number}."
            : $"Added {Count(result.Added, "record")} and updated {Count(result.Updated, "record")}.";
        if (result.Problems.Count == 0)
        {
            SuccessMessage = done;
        }
        else if (result.Added + result.Updated > 0)
        {
            SuccessMessage = $"{done} Some lines were refused. See below.";
        }
    });

    private async Task<ImportResult> ImportStockAsync(string text)
    {
        try
        {
            var result = await _transfer.ImportAsync(new DataImportRequest(DataKind.Stock, text, _stockKey ??= Guid.NewGuid()), CancellationToken.None);
            _stockKey = null;
            return result;
        }
        catch (SavedSinceException)
        {
            // Told that the last one was posted: the next is another.
            _stockKey = null;
            throw;
        }
    }

    private static string Count(int count, string what) => count == 1 ? $"1 {what}" : $"{count} {what}s";
}
