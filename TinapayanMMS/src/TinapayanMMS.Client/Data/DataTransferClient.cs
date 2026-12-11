using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.Data;

/// <summary>IDataTransfer over the wire: <c>/api/v1/data</c>.</summary>
public sealed class DataTransferClient(ServerConnection server) : IDataTransfer
{
    public Task<CsvText> ExportAsync(DataKind kind, CancellationToken cancellationToken) =>
        server.GetAsync($"/api/v1/data/{kind}", DataWireJson.Default.CsvText, cancellationToken);

    public Task<ImportResult> ImportAsync(DataImportRequest request, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/data/import", request, DataWireJson.Default.DataImportRequest, DataWireJson.Default.ImportResult, cancellationToken);
}
