using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Returns;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>The requisitions, their releases, and the returns to stores (docs/plan/server.md).</summary>
internal static class RequisitionEndpoints
{
    public static IEndpointRouteBuilder MapRequisitions(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/requisitions").RequireAuthorization();
        group.MapGet("/", (IRequisitionQueries queries, CancellationToken ct) => queries.ListAsync(ct));
        group.MapGet("/{id:int}", (int id, IRequisitionQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        group.MapGet("/choices", (IRequisitionQueries queries, CancellationToken ct) => queries.GetChoicesAsync(ct));
        group.MapPost("/", async (RequisitionSaveRequest request, IRequisitionEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        group.MapPost("/submit", async (RequisitionSaveRequest request, IRequisitionEditor editor, CancellationToken ct) => new IdResult(await editor.SubmitAsync(request, ct)));
        group.MapPost("/approve", async (RequisitionApproval approval, IRequisitionEditor editor, CancellationToken ct) =>
        {
            await editor.ApproveAsync(approval, ct);
            return Results.NoContent();
        });
        MapStep(group, "/reject", (editor, step, ct) => editor.RejectAsync(step, ct));
        MapStep(group, "/close-short", (editor, step, ct) => editor.CloseShortAsync(step, ct));
        MapStep(group, "/cancel", (editor, step, ct) => editor.CancelAsync(step, ct));
        group.MapDelete("/{id:int}", async (int id, IRequisitionEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteAsync(id, ct);
            return Results.NoContent();
        });
        var releases = endpoints.MapGroup("/api/v1/releases").RequireAuthorization();
        releases.MapGet("/plan/{requisitionId:int}", (int requisitionId, IReleaseQueries queries, CancellationToken ct) => queries.GetPlanAsync(requisitionId, ct));
        releases.MapPost("/", async (ReleaseRequest request, IReleaseEditor editor, CancellationToken ct) => new IdResult(await editor.PostAsync(request, ct)));

        var returns = endpoints.MapGroup("/api/v1/returns").RequireAuthorization();
        returns.MapGet("/", (IStoresReturnQueries queries, CancellationToken ct) => queries.ListAsync(ct));
        returns.MapGet("/{id:int}", (int id, IStoresReturnQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        returns.MapGet("/choices", (IStoresReturnQueries queries, CancellationToken ct) => queries.GetChoicesAsync(ct));
        returns.MapPost("/", async (StoresReturnSaveRequest request, IStoresReturnEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        returns.MapPost("/post", async (StoresReturnSaveRequest request, IStoresReturnEditor editor, CancellationToken ct) => new IdResult(await editor.PostAsync(request, ct)));
        returns.MapDelete("/{id:int}", async (int id, IStoresReturnEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteAsync(id, ct);
            return Results.NoContent();
        });
        return endpoints;
    }

    private static void MapStep(RouteGroupBuilder group, string path, Func<IRequisitionEditor, RequisitionStep, CancellationToken, Task> take) =>
        group.MapPost(path, async (RequisitionStep step, IRequisitionEditor editor, CancellationToken ct) =>
        {
            await take(editor, step, ct);
            return Results.NoContent();
        });
}
