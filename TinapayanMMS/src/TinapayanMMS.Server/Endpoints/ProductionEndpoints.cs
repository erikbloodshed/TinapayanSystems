using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Sessions;
using TinapayanMMS.UseCases.Production;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>
/// What TinapayanBMS asks of the warehouse with its key (docs/adr/0038, docs/plan/server.md): which server this is, and its
/// stock. Its requisitions and returns are retired (docs/adr/0050), and their calls are answered 404.
/// </summary>
internal static class ProductionEndpoints
{
    public static IEndpointRouteBuilder MapProduction(this IEndpointRouteBuilder endpoints)
    {
        var production = endpoints.MapGroup("/api/v1/production").RequireAuthorization(AppKeyAuthentication.Opening(AppKeyUse.Production));
        production.MapGet("/status", (IProductionDesk desk, CancellationToken ct) => desk.GetStatusAsync(StatusEndpoints.Version, ct));
        production.MapGet("/stock", (DateOnly inDateOn, Guid? besides, IProductionDesk desk, CancellationToken ct) => desk.GetStockAsync(inDateOn, besides, ct));
        return endpoints;
    }
}
