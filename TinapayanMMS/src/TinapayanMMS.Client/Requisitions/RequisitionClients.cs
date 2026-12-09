using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Returns;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.Requisitions;

/// <summary>IRequisitionQueries over the wire: <c>/api/v1/requisitions</c>.</summary>
public sealed class RequisitionQueriesClient(ServerConnection server) : IRequisitionQueries
{
    public Task<IReadOnlyList<RequisitionSummary>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/requisitions", RequisitionsWireJson.Default.IReadOnlyListRequisitionSummary, cancellationToken);

    public Task<RequisitionDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/requisitions/{id}"), RequisitionsWireJson.Default.RequisitionDetail, cancellationToken);

    public Task<RequisitionChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/requisitions/choices", RequisitionsWireJson.Default.RequisitionChoices, cancellationToken);
}

/// <summary>IRequisitionEditor over the wire: <c>/api/v1/requisitions</c>.</summary>
public sealed class RequisitionEditorClient(ServerConnection server) : IRequisitionEditor
{
    public async Task<int> SaveAsync(RequisitionSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/requisitions", request, RequisitionsWireJson.Default.RequisitionSaveRequest, RequisitionsWireJson.Default.IdResult, cancellationToken)).Id;

    public async Task<int> SubmitAsync(RequisitionSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/requisitions/submit", request, RequisitionsWireJson.Default.RequisitionSaveRequest, RequisitionsWireJson.Default.IdResult, cancellationToken)).Id;

    public Task ApproveAsync(RequisitionApproval approval, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/requisitions/approve", approval, RequisitionsWireJson.Default.RequisitionApproval, cancellationToken);

    public Task RejectAsync(RequisitionStep step, CancellationToken cancellationToken) => Step("reject", step, cancellationToken);

    public Task CloseShortAsync(RequisitionStep step, CancellationToken cancellationToken) => Step("close-short", step, cancellationToken);

    public Task CancelAsync(RequisitionStep step, CancellationToken cancellationToken) => Step("cancel", step, cancellationToken);

    public Task DeleteAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/requisitions/{id}"), cancellationToken);

    private Task Step(string path, RequisitionStep step, CancellationToken cancellationToken) =>
        server.PostAsync($"/api/v1/requisitions/{path}", step, RequisitionsWireJson.Default.RequisitionStep, cancellationToken);
}

/// <summary>IReleaseQueries over the wire: <c>/api/v1/releases</c>.</summary>
public sealed class ReleaseQueriesClient(ServerConnection server) : IReleaseQueries
{
    public Task<ReleasePlan> GetPlanAsync(int requisitionId, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/releases/plan/{requisitionId}"), RequisitionsWireJson.Default.ReleasePlan, cancellationToken);
}

/// <summary>IReleaseEditor over the wire: <c>/api/v1/releases</c>.</summary>
public sealed class ReleaseEditorClient(ServerConnection server) : IReleaseEditor
{
    public async Task<int> PostAsync(ReleaseRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/releases", request, RequisitionsWireJson.Default.ReleaseRequest, RequisitionsWireJson.Default.IdResult, cancellationToken)).Id;
}

/// <summary>IStoresReturnQueries over the wire: <c>/api/v1/returns</c>.</summary>
public sealed class StoresReturnQueriesClient(ServerConnection server) : IStoresReturnQueries
{
    public Task<IReadOnlyList<StoresReturnSummary>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/returns", RequisitionsWireJson.Default.IReadOnlyListStoresReturnSummary, cancellationToken);

    public Task<StoresReturnDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/returns/{id}"), RequisitionsWireJson.Default.StoresReturnDetail, cancellationToken);

    public Task<StoresReturnChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/returns/choices", RequisitionsWireJson.Default.StoresReturnChoices, cancellationToken);
}

/// <summary>IStoresReturnEditor over the wire: <c>/api/v1/returns</c>.</summary>
public sealed class StoresReturnEditorClient(ServerConnection server) : IStoresReturnEditor
{
    public async Task<int> SaveAsync(StoresReturnSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/returns", request, RequisitionsWireJson.Default.StoresReturnSaveRequest, RequisitionsWireJson.Default.IdResult, cancellationToken)).Id;

    public async Task<int> PostAsync(StoresReturnSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/returns/post", request, RequisitionsWireJson.Default.StoresReturnSaveRequest, RequisitionsWireJson.Default.IdResult, cancellationToken)).Id;

    public Task DeleteAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/returns/{id}"), cancellationToken);
}
