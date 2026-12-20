using TinapayanMMS.Client.Connection;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.StockReturns;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.StockReturns;

/// <summary>IStockReturnQueries over the wire: <c>/api/v1/stock-returns</c>.</summary>
public sealed class StockReturnQueriesClient(ServerConnection server) : IStockReturnQueries
{
    public Task<IReadOnlyList<StockReturnSummary>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/stock-returns", TransfersWireJson.Default.IReadOnlyListStockReturnSummary, cancellationToken);

    public Task<StockReturnDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/stock-returns/{id}"), TransfersWireJson.Default.StockReturnDetail, cancellationToken);

    public Task<StockReturnChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/stock-returns/choices", TransfersWireJson.Default.StockReturnChoices, cancellationToken);

    public Task<IReadOnlyList<ReturnSourceLine>> SourcesAsync(ReturnDirection direction, int partyId, CancellationToken cancellationToken) =>
        server.GetAsync(
            FormattableString.Invariant($"/api/v1/stock-returns/sources/{direction}/{partyId}"), TransfersWireJson.Default.IReadOnlyListReturnSourceLine, cancellationToken);
}

/// <summary>IStockReturnEditor over the wire: <c>/api/v1/stock-returns</c>.</summary>
public sealed class StockReturnEditorClient(ServerConnection server) : IStockReturnEditor
{
    public Task<int> SaveAsync(StockReturnSaveRequest request, CancellationToken cancellationToken) => Post("/api/v1/stock-returns", request, cancellationToken);

    public Task<int> ReturnAsync(StockReturnSaveRequest request, CancellationToken cancellationToken) => Post("/api/v1/stock-returns/return", request, cancellationToken);

    public Task ReopenAsync(StockReturnStep step, CancellationToken cancellationToken) => Step("reopen", step, cancellationToken);

    public Task DeleteAsync(StockReturnStep step, CancellationToken cancellationToken) => Step("delete", step, cancellationToken);

    private async Task<int> Post(string path, StockReturnSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync(path, request, TransfersWireJson.Default.StockReturnSaveRequest, TransfersWireJson.Default.IdResult, cancellationToken)).Id;

    private Task Step(string path, StockReturnStep step, CancellationToken cancellationToken) =>
        server.PostAsync($"/api/v1/stock-returns/{path}", step, TransfersWireJson.Default.StockReturnStep, cancellationToken);
}
