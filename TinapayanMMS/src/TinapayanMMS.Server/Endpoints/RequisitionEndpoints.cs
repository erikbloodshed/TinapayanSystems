using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>The requisitions (docs/plan/server.md).</summary>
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
        return endpoints;
    }

    private static void MapStep(RouteGroupBuilder group, string path, Func<IRequisitionEditor, RequisitionStep, CancellationToken, Task> take) =>
        group.MapPost(path, async (RequisitionStep step, IRequisitionEditor editor, CancellationToken ct) =>
        {
            await take(editor, step, ct);
            return Results.NoContent();
        });
}
