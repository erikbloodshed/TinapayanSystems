using TinapayanMMS.Client.Connection;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.StockControl;

/// <summary>IStockControlQueries over the wire: <c>/api/v1/stock-control</c>.</summary>
public sealed class StockControlQueriesClient(ServerConnection server) : IStockControlQueries
{
    public Task<StockControlChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/stock-control/choices", StockControlWireJson.Default.StockControlChoices, cancellationToken);
}

/// <summary>IStockAdjustmentQueries over the wire: <c>/api/v1/stock-adjustments</c>.</summary>
public sealed class StockAdjustmentQueriesClient(ServerConnection server) : IStockAdjustmentQueries
{
    public Task<IReadOnlyList<StockAdjustmentSummary>> ListAsync(AdjustmentKind kind, CancellationToken cancellationToken) =>
        server.GetAsync($"/api/v1/stock-adjustments?kind={kind}", StockControlWireJson.Default.IReadOnlyListStockAdjustmentSummary, cancellationToken);

    public Task<StockAdjustmentDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/stock-adjustments/{id}"), StockControlWireJson.Default.StockAdjustmentDetail, cancellationToken);
}

/// <summary>IStockAdjustmentEditor over the wire: <c>/api/v1/stock-adjustments</c>.</summary>
public sealed class StockAdjustmentEditorClient(ServerConnection server) : IStockAdjustmentEditor
{
    public async Task<int> SaveAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/stock-adjustments", request, StockControlWireJson.Default.StockAdjustmentSaveRequest, StockControlWireJson.Default.IdResult, cancellationToken)).Id;

    public async Task<int> SubmitAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/stock-adjustments/submit", request, StockControlWireJson.Default.StockAdjustmentSaveRequest, StockControlWireJson.Default.IdResult, cancellationToken)).Id;

    public Task ApproveAsync(StockAdjustmentStep step, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/stock-adjustments/approve", step, StockControlWireJson.Default.StockAdjustmentStep, cancellationToken);

    public Task DeclineAsync(StockAdjustmentStep step, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/stock-adjustments/decline", step, StockControlWireJson.Default.StockAdjustmentStep, cancellationToken);

    public Task DeleteAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/stock-adjustments/{id}"), cancellationToken);
}

/// <summary>ICountSheetQueries over the wire: <c>/api/v1/count-sheets</c>.</summary>
public sealed class CountSheetQueriesClient(ServerConnection server) : ICountSheetQueries
{
    public Task<IReadOnlyList<CountSheetSummary>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/count-sheets", StockControlWireJson.Default.IReadOnlyListCountSheetSummary, cancellationToken);

    public Task<CountSheetDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/count-sheets/{id}"), StockControlWireJson.Default.CountSheetDetail, cancellationToken);
}

/// <summary>ICountSheetEditor over the wire: <c>/api/v1/count-sheets</c>.</summary>
public sealed class CountSheetEditorClient(ServerConnection server) : ICountSheetEditor
{
    public Task<int> SaveAsync(CountSheetSaveRequest request, CancellationToken cancellationToken) => PostAsync("", request, cancellationToken);

    public Task<int> StartAsync(CountSheetSaveRequest request, CancellationToken cancellationToken) => PostAsync("/start", request, cancellationToken);

    public Task<int> CompleteAsync(CountSheetSaveRequest request, CancellationToken cancellationToken) => PostAsync("/complete", request, cancellationToken);

    public Task CancelAsync(CountSheetStep step, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/count-sheets/cancel", step, StockControlWireJson.Default.CountSheetStep, cancellationToken);

    private async Task<int> PostAsync(string path, CountSheetSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync($"/api/v1/count-sheets{path}", request, StockControlWireJson.Default.CountSheetSaveRequest, StockControlWireJson.Default.IdResult, cancellationToken)).Id;
}

/// <summary>IStockTransferQueries over the wire: <c>/api/v1/transfers</c>.</summary>
public sealed class StockTransferQueriesClient(ServerConnection server) : IStockTransferQueries
{
    public Task<IReadOnlyList<StockTransferSummary>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/transfers", StockControlWireJson.Default.IReadOnlyListStockTransferSummary, cancellationToken);

    public Task<StockTransferDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/transfers/{id}"), StockControlWireJson.Default.StockTransferDetail, cancellationToken);
}

/// <summary>IStockTransferEditor over the wire: <c>/api/v1/transfers</c>.</summary>
public sealed class StockTransferEditorClient(ServerConnection server) : IStockTransferEditor
{
    public async Task<int> SaveAsync(StockTransferSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/transfers", request, StockControlWireJson.Default.StockTransferSaveRequest, StockControlWireJson.Default.IdResult, cancellationToken)).Id;

    public async Task<int> PostAsync(StockTransferSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/transfers/post", request, StockControlWireJson.Default.StockTransferSaveRequest, StockControlWireJson.Default.IdResult, cancellationToken)).Id;

    public Task DeleteAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/transfers/{id}"), cancellationToken);
}
