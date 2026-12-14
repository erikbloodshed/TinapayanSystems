using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.QuickFind;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>Settings → Import and Export's CSV files out and in, for administrators, and Find's records (docs/plan/server.md).</summary>
internal static class DataEndpoints
{
    public static IEndpointRouteBuilder MapData(this IEndpointRouteBuilder endpoints)
    {
        var data = endpoints.MapGroup("/api/v1/data").RequireAuthorization();
        data.MapGet("/{kind}", (DataKind kind, IDataTransfer transfer, CancellationToken ct) => transfer.ExportAsync(kind, ct));
        data.MapPost("/import", (DataImportRequest request, IDataTransfer transfer, CancellationToken ct) => transfer.ImportAsync(request, ct));
        endpoints.MapGet("/api/v1/find", (IQuickFindQueries queries, CancellationToken ct) => queries.ReadAsync(ct)).RequireAuthorization();
        return endpoints;
    }
}
