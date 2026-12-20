using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.MaterialTransfers;

/// <summary>IMaterialTransferQueries over the wire: <c>/api/v1/material-transfers</c>.</summary>
public sealed class MaterialTransferQueriesClient(ServerConnection server) : IMaterialTransferQueries
{
    public Task<IReadOnlyList<MaterialTransferSummary>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/material-transfers", TransfersWireJson.Default.IReadOnlyListMaterialTransferSummary, cancellationToken);

    public Task<MaterialTransferDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/material-transfers/{id}"), TransfersWireJson.Default.MaterialTransferDetail, cancellationToken);

    public Task<MaterialTransferChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/material-transfers/choices", TransfersWireJson.Default.MaterialTransferChoices, cancellationToken);
}

/// <summary>IMaterialTransferEditor over the wire: <c>/api/v1/material-transfers</c>.</summary>
public sealed class MaterialTransferEditorClient(ServerConnection server) : IMaterialTransferEditor
{
    public Task<int> SaveAsync(MaterialTransferSaveRequest request, CancellationToken cancellationToken) => Post("/api/v1/material-transfers", request, cancellationToken);

    public Task<int> TransferAsync(MaterialTransferSaveRequest request, CancellationToken cancellationToken) =>
        Post("/api/v1/material-transfers/transfer", request, cancellationToken);

    public Task ReopenAsync(MaterialTransferStep step, CancellationToken cancellationToken) => Step("reopen", step, cancellationToken);

    public Task DeleteAsync(MaterialTransferStep step, CancellationToken cancellationToken) => Step("delete", step, cancellationToken);

    private async Task<int> Post(string path, MaterialTransferSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync(path, request, TransfersWireJson.Default.MaterialTransferSaveRequest, TransfersWireJson.Default.IdResult, cancellationToken)).Id;

    private Task Step(string path, MaterialTransferStep step, CancellationToken cancellationToken) =>
        server.PostAsync($"/api/v1/material-transfers/{path}", step, TransfersWireJson.Default.MaterialTransferStep, cancellationToken);
}
