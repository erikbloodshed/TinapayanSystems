using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Accounts;

namespace TinapayanMMS.UseCases.Data;

/// <inheritdoc cref="IDataTransfer"/>
internal sealed class DataTransfer(RecordTransfers records, OpeningStock stock, ICurrentUser current) : IDataTransfer
{
    public async Task<CsvText> ExportAsync(DataKind kind, CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        return new(kind switch
        {
            DataKind.Items => await records.ExportItemsAsync(cancellationToken),
            DataKind.Suppliers => await records.ExportSuppliersAsync(cancellationToken),
            DataKind.Catalog => await records.ExportCatalogAsync(cancellationToken),
            _ => await stock.ExportAsync(cancellationToken),
        });
    }

    public async Task<ImportResult> ImportAsync(DataImportRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureAdministrator(user);
        var lines = CsvLines.Read(request.Csv);
        return request.Kind switch
        {
            DataKind.Items => await records.ImportItemsAsync(lines, cancellationToken),
            DataKind.Suppliers => await records.ImportSuppliersAsync(lines, cancellationToken),
            DataKind.Catalog => await records.ImportCatalogAsync(lines, cancellationToken),
            _ => await stock.ImportAsync(request, lines, user.Id, cancellationToken),
        };
    }
}
