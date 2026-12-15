using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.Purchasing;

/// <summary>IPurchaseOrderQueries over the wire: <c>/api/v1/purchase-orders</c>.</summary>
public sealed class PurchaseOrderQueriesClient(ServerConnection server) : IPurchaseOrderQueries
{
    public Task<IReadOnlyList<PurchaseOrderSummary>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/purchase-orders", PurchasingWireJson.Default.IReadOnlyListPurchaseOrderSummary, cancellationToken);

    public Task<PurchaseOrderDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/purchase-orders/{id}"), PurchasingWireJson.Default.PurchaseOrderDetail, cancellationToken);

    public Task<PurchasingChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/purchase-orders/choices", PurchasingWireJson.Default.PurchasingChoices, cancellationToken);

    public Task<IReadOnlyList<ReorderLine>> ReorderAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/purchase-orders/reorder", PurchasingWireJson.Default.IReadOnlyListReorderLine, cancellationToken);
}

/// <summary>IPurchaseOrderEditor over the wire: <c>/api/v1/purchase-orders</c>.</summary>
public sealed class PurchaseOrderEditorClient(ServerConnection server) : IPurchaseOrderEditor
{
    public async Task<int> SaveAsync(PurchaseOrderSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/purchase-orders", request, PurchasingWireJson.Default.PurchaseOrderSaveRequest, PurchasingWireJson.Default.IdResult, cancellationToken)).Id;

    public async Task<int> SubmitAsync(PurchaseOrderSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/purchase-orders/submit", request, PurchasingWireJson.Default.PurchaseOrderSaveRequest, PurchasingWireJson.Default.IdResult, cancellationToken)).Id;

    public Task ApproveAsync(PurchaseOrderStep step, CancellationToken cancellationToken) => Step("approve", step, cancellationToken);

    public Task DeclineAsync(PurchaseOrderStep step, CancellationToken cancellationToken) => Step("decline", step, cancellationToken);

    public Task PlaceAsync(PurchaseOrderStep step, CancellationToken cancellationToken) => Step("place", step, cancellationToken);

    public Task CompleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken) => Step("complete", step, cancellationToken);

    public Task ReopenAsync(PurchaseOrderStep step, CancellationToken cancellationToken) => Step("reopen", step, cancellationToken);

    public Task CancelAsync(PurchaseOrderStep step, CancellationToken cancellationToken) => Step("cancel", step, cancellationToken);

    public Task DeleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken) => Step("delete", step, cancellationToken);

    public Task<IReadOnlyList<int>> MakeOrdersAsync(MakeOrdersRequest request, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/purchase-orders/make", request, PurchasingWireJson.Default.MakeOrdersRequest, PurchasingWireJson.Default.IReadOnlyListInt32, cancellationToken);

    private Task Step(string path, PurchaseOrderStep step, CancellationToken cancellationToken) =>
        server.PostAsync($"/api/v1/purchase-orders/{path}", step, PurchasingWireJson.Default.PurchaseOrderStep, cancellationToken);
}

/// <summary>IPurchaseOrderStockEditor over the wire: an order's Receive tab, <c>/api/v1/purchase-orders</c>.</summary>
public sealed class PurchaseOrderStockEditorClient(ServerConnection server) : IPurchaseOrderStockEditor
{
    public Task<PurchaseOrderStock> GetAsync(int orderId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/purchase-orders/{orderId}/stock"), PurchasingWireJson.Default.PurchaseOrderStock, cancellationToken);

    public Task SaveAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/purchase-orders/drafts", request, PurchasingWireJson.Default.PurchaseOrderStockRequest, cancellationToken);

    public async Task<string> ReceiveAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken) =>
        (await server.PostAsync("/api/v1/purchase-orders/receive", request, PurchasingWireJson.Default.PurchaseOrderStockRequest, PurchasingWireJson.Default.TextResult, cancellationToken)).Text;

    public async Task<string> ReturnAsync(PurchaseOrderStockRequest request, CancellationToken cancellationToken) =>
        (await server.PostAsync("/api/v1/purchase-orders/return", request, PurchasingWireJson.Default.PurchaseOrderStockRequest, PurchasingWireJson.Default.TextResult, cancellationToken)).Text;
}

/// <summary>IApprovalQueries over the wire: <c>/api/v1/approvals</c>.</summary>
public sealed class ApprovalQueriesClient(ServerConnection server) : IApprovalQueries
{
    public Task<ApprovalsWaiting> GetWaitingAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/approvals", PurchasingWireJson.Default.ApprovalsWaiting, cancellationToken);
}

/// <summary>ISupplierReturnQueries over the wire: <c>/api/v1/supplier-returns</c>.</summary>
public sealed class SupplierReturnQueriesClient(ServerConnection server) : ISupplierReturnQueries
{
    public Task<IReadOnlyList<SupplierReturnSummary>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/supplier-returns", PurchasingWireJson.Default.IReadOnlyListSupplierReturnSummary, cancellationToken);

    public Task<SupplierReturnDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/supplier-returns/{id}"), PurchasingWireJson.Default.SupplierReturnDetail, cancellationToken);

    public Task<SupplierReturnChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/supplier-returns/choices", PurchasingWireJson.Default.SupplierReturnChoices, cancellationToken);
}

/// <summary>ISupplierReturnEditor over the wire: <c>/api/v1/supplier-returns</c>.</summary>
public sealed class SupplierReturnEditorClient(ServerConnection server) : ISupplierReturnEditor
{
    public async Task<int> SaveAsync(SupplierReturnSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/supplier-returns", request, PurchasingWireJson.Default.SupplierReturnSaveRequest, PurchasingWireJson.Default.IdResult, cancellationToken)).Id;

    public async Task<int> PostAsync(SupplierReturnSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/supplier-returns/post", request, PurchasingWireJson.Default.SupplierReturnSaveRequest, PurchasingWireJson.Default.IdResult, cancellationToken)).Id;

    public Task DeleteAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/supplier-returns/{id}"), cancellationToken);
}
