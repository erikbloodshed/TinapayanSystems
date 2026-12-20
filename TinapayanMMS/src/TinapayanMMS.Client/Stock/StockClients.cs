using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.Stock;

/// <summary>IStockQueries over the wire: <c>/api/v1/stock</c>.</summary>
public sealed class StockQueriesClient(ServerConnection server) : IStockQueries
{
    public Task<ItemStock> GetItemStockAsync(int itemId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/stock/items/{itemId}"), StockWireJson.Default.ItemStock, cancellationToken);

    public Task<IReadOnlyList<StockCardLine>> GetStockCardAsync(int itemId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/stock/items/{itemId}/card"), StockWireJson.Default.IReadOnlyListStockCardLine, cancellationToken);

    public Task<IReadOnlyList<ItemOrderLine>> GetOrderHistoryAsync(int itemId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/stock/items/{itemId}/orders"), StockWireJson.Default.IReadOnlyListItemOrderLine, cancellationToken);
}
