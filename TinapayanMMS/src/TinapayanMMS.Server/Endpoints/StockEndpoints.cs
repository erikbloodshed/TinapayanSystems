using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>Receiving and an item's stock (docs/plan/server.md).</summary>
internal static class StockEndpoints
{
    public static IEndpointRouteBuilder MapStock(this IEndpointRouteBuilder endpoints)
    {
        var receipts = endpoints.MapGroup("/api/v1/receipts").RequireAuthorization();
        receipts.MapGet("/", (IReceiptQueries queries, CancellationToken ct) => queries.ListAsync(ct));
        receipts.MapGet("/{id:int}", (int id, IReceiptQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        receipts.MapGet("/choices", (IReceiptQueries queries, CancellationToken ct) => queries.GetChoicesAsync(ct));
        receipts.MapPost("/", async (ReceiptSaveRequest request, IReceiptEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        receipts.MapPost("/post", async (ReceiptSaveRequest request, IReceiptEditor editor, CancellationToken ct) => new IdResult(await editor.PostAsync(request, ct)));
        receipts.MapDelete("/{id:int}", async (int id, IReceiptEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteAsync(id, ct);
            return Results.NoContent();
        });

        var stock = endpoints.MapGroup("/api/v1/stock").RequireAuthorization();
        stock.MapGet("/items/{id:int}", (int id, IStockQueries queries, CancellationToken ct) => queries.GetItemStockAsync(id, ct));
        stock.MapGet("/items/{id:int}/card", (int id, IStockQueries queries, CancellationToken ct) => queries.GetStockCardAsync(id, ct));
        return endpoints;
    }
}
