namespace TinapayanMMS.UseCases.Data;

/// <summary>What Settings → Import and Export imports and exports.</summary>
public enum DataKind
{
    /// <summary>The items, with their units, reorder figures, preferred supplier and default place.</summary>
    Items,

    Suppliers,

    /// <summary>What each supplier sells: a row per supplier and item, with their code, pack, last price and lead time.</summary>
    Catalog,

    /// <summary>Exported: the stock on hand by place. Imported: opening stock, posted as one adjustment.</summary>
    Stock,
}

/// <summary>A file's text, as CSV.</summary>
public sealed record CsvText(string Text);

/// <summary>A CSV file to import, as the kind of data it holds. <paramref name="SaveKey"/> is the import's own, the same each time it's sent (docs/adr/0054).</summary>
public sealed record DataImportRequest(DataKind Kind, string Csv, Guid? SaveKey = null);

/// <summary>
/// What an import did: how many records it added and updated, and each line it refused, with its number and why. Opening
/// stock is posted whole or not at all: with a line refused, nothing is posted and <paramref name="Added"/> is 0.
/// </summary>
public sealed record ImportResult(int Added, int Updated, IReadOnlyList<string> Problems, string? FormNumber = null);

/// <summary>Settings → Import and Export, for administrators: CSV files in and out, their columns read by the header's names.</summary>
public interface IDataTransfer
{
    Task<CsvText> ExportAsync(DataKind kind, CancellationToken cancellationToken);

    Task<ImportResult> ImportAsync(DataImportRequest request, CancellationToken cancellationToken);
}
