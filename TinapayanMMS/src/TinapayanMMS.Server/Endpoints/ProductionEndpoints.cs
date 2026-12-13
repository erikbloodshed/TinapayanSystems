using TinapayanMMS.Server.Sessions;
using TinapayanMMS.UseCases.Production;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>What TinapayanBMS asks of the warehouse with its key (docs/adr/0038, docs/plan/server.md).</summary>
internal static class ProductionEndpoints
{
    public static IEndpointRouteBuilder MapProduction(this IEndpointRouteBuilder endpoints)
    {
        var production = endpoints.MapGroup("/api/v1/production")
            .RequireAuthorization(policy => policy.AddAuthenticationSchemes(AppKeyAuthentication.SchemeName).RequireAuthenticatedUser());
        production.MapGet("/status", (IProductionDesk desk, CancellationToken ct) => desk.GetStatusAsync(StatusEndpoints.Version, ct));
        production.MapGet("/stock", (DateOnly inDateOn, Guid? besides, IProductionDesk desk, CancellationToken ct) => desk.GetStockAsync(inDateOn, besides, ct));
        production.MapPut("/requisitions/{sourceId:guid}", (Guid sourceId, ProductionRequest request, IProductionDesk desk, CancellationToken ct) => desk.FileAsync(sourceId, request, ct));
        production.MapGet("/requisitions/{sourceId:guid}", (Guid sourceId, IProductionDesk desk, CancellationToken ct) => desk.GetAsync(sourceId, ct));
        production.MapPost("/requisitions/{sourceId:guid}/cancel", (Guid sourceId, ProductionCancel cancel, IProductionDesk desk, CancellationToken ct) => desk.CancelAsync(sourceId, cancel, ct));
        production.MapPut("/returns/{sourceId:guid}", async (Guid sourceId, ProductionReturn missing, IProductionDesk desk, CancellationToken ct) =>
        {
            await desk.ReturnAsync(sourceId, missing, ct);
            return Results.NoContent();
        });
        return endpoints;
    }
}
