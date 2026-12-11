using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.Stock;

/// <summary>IReceiptQueries over the wire: <c>/api/v1/receipts</c>.</summary>
public sealed class ReceiptQueriesClient(ServerConnection server) : IReceiptQueries
{
    public Task<IReadOnlyList<ReceiptSummary>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/receipts", StockWireJson.Default.IReadOnlyListReceiptSummary, cancellationToken);

    public Task<ReceiptDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/receipts/{id}"), StockWireJson.Default.ReceiptDetail, cancellationToken);

    public Task<ReceivingChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/receipts/choices", StockWireJson.Default.ReceivingChoices, cancellationToken);
}

/// <summary>IReceiptEditor over the wire: <c>/api/v1/receipts</c>.</summary>
public sealed class ReceiptEditorClient(ServerConnection server) : IReceiptEditor
{
    public async Task<int> SaveAsync(ReceiptSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/receipts", request, StockWireJson.Default.ReceiptSaveRequest, StockWireJson.Default.IdResult, cancellationToken)).Id;

    public async Task<int> PostAsync(ReceiptSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/receipts/post", request, StockWireJson.Default.ReceiptSaveRequest, StockWireJson.Default.IdResult, cancellationToken)).Id;

    public Task DeleteAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/receipts/{id}"), cancellationToken);
}

/// <summary>IStockQueries over the wire: <c>/api/v1/stock</c>.</summary>
public sealed class StockQueriesClient(ServerConnection server) : IStockQueries
{
    public Task<ItemStock> GetItemStockAsync(int itemId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/stock/items/{itemId}"), StockWireJson.Default.ItemStock, cancellationToken);

    public Task<IReadOnlyList<StockCardLine>> GetStockCardAsync(int itemId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/stock/items/{itemId}/card"), StockWireJson.Default.IReadOnlyListStockCardLine, cancellationToken);
}
