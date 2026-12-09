using TinapayanMMS.UseCases.Data;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>Settings → Data: CSV files out and in, for administrators (docs/plan/server.md).</summary>
internal static class DataEndpoints
{
    public static IEndpointRouteBuilder MapData(this IEndpointRouteBuilder endpoints)
    {
        var data = endpoints.MapGroup("/api/v1/data").RequireAuthorization();
        data.MapGet("/{kind}", (DataKind kind, IDataTransfer transfer, CancellationToken ct) => transfer.ExportAsync(kind, ct));
        data.MapPost("/import", (DataImportRequest request, IDataTransfer transfer, CancellationToken ct) => transfer.ImportAsync(request, ct));
        return endpoints;
    }
}
