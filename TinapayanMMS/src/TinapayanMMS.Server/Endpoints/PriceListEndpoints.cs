using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Sessions;
using TinapayanMMS.UseCases.Prices;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>What TinapayanRMS reads of prices with its key (docs/adr/0039, docs/plan/server.md).</summary>
internal static class PriceListEndpoints
{
    public static IEndpointRouteBuilder MapPriceList(this IEndpointRouteBuilder endpoints)
    {
        var prices = endpoints.MapGroup("/api/v1/prices").RequireAuthorization(AppKeyAuthentication.Opening(AppKeyUse.Prices));
        prices.MapGet("/status", (IPriceList list) => list.GetStatus(StatusEndpoints.Version));
        prices.MapGet("/items", (IPriceList list, CancellationToken ct) => list.GetItemsAsync(ct));
        return endpoints;
    }
}
