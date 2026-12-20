using TinapayanMMS.UseCases.Stock;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>An item's stock (docs/plan/server.md). Goods are received on their purchase order (PurchasingEndpoints).</summary>
internal static class StockEndpoints
{
    public static IEndpointRouteBuilder MapStock(this IEndpointRouteBuilder endpoints)
    {
        var stock = endpoints.MapGroup("/api/v1/stock").RequireAuthorization();
        stock.MapGet("/items/{id:int}", (int id, IStockQueries queries, CancellationToken ct) => queries.GetItemStockAsync(id, ct));
        stock.MapGet("/items/{id:int}/card", (int id, IStockQueries queries, CancellationToken ct) => queries.GetStockCardAsync(id, ct));
        stock.MapGet("/items/{id:int}/orders", (int id, IStockQueries queries, CancellationToken ct) => queries.GetOrderHistoryAsync(id, ct));
        return endpoints;
    }
}
