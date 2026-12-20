using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.StockReturns;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>The material transfers, and the returns to a supplier and to storage (docs/adr/0050, docs/plan/server.md).</summary>
internal static class TransferEndpoints
{
    public static IEndpointRouteBuilder MapMaterialTransfers(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/material-transfers").RequireAuthorization();
        group.MapGet("/", (IMaterialTransferQueries queries, CancellationToken ct) => queries.ListAsync(ct));
        group.MapGet("/{id:int}", (int id, IMaterialTransferQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        group.MapGet("/choices", (IMaterialTransferQueries queries, CancellationToken ct) => queries.GetChoicesAsync(ct));
        group.MapPost("/", async (MaterialTransferSaveRequest request, IMaterialTransferEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        group.MapPost("/transfer", async (MaterialTransferSaveRequest request, IMaterialTransferEditor editor, CancellationToken ct) =>
            new IdResult(await editor.TransferAsync(request, ct)));
        MapTransferStep(group, "/reopen", (editor, step, ct) => editor.ReopenAsync(step, ct));
        MapTransferStep(group, "/delete", (editor, step, ct) => editor.DeleteAsync(step, ct));
        return endpoints;
    }

    private static void MapTransferStep(RouteGroupBuilder group, string path, Func<IMaterialTransferEditor, MaterialTransferStep, CancellationToken, Task> take) =>
        group.MapPost(path, async (MaterialTransferStep step, IMaterialTransferEditor editor, CancellationToken ct) =>
        {
            await take(editor, step, ct);
            return Results.NoContent();
        });

    public static IEndpointRouteBuilder MapStockReturns(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/stock-returns").RequireAuthorization();
        group.MapGet("/", (IStockReturnQueries queries, CancellationToken ct) => queries.ListAsync(ct));
        group.MapGet("/{id:int}", (int id, IStockReturnQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        group.MapGet("/choices", (IStockReturnQueries queries, CancellationToken ct) => queries.GetChoicesAsync(ct));
        group.MapGet("/sources/{direction}/{partyId:int}", (ReturnDirection direction, int partyId, IStockReturnQueries queries, CancellationToken ct) =>
            queries.SourcesAsync(direction, partyId, ct));
        group.MapPost("/", async (StockReturnSaveRequest request, IStockReturnEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        group.MapPost("/return", async (StockReturnSaveRequest request, IStockReturnEditor editor, CancellationToken ct) =>
            new IdResult(await editor.ReturnAsync(request, ct)));
        MapReturnStep(group, "/reopen", (editor, step, ct) => editor.ReopenAsync(step, ct));
        MapReturnStep(group, "/delete", (editor, step, ct) => editor.DeleteAsync(step, ct));
        return endpoints;
    }

    private static void MapReturnStep(RouteGroupBuilder group, string path, Func<IStockReturnEditor, StockReturnStep, CancellationToken, Task> take) =>
        group.MapPost(path, async (StockReturnStep step, IStockReturnEditor editor, CancellationToken ct) =>
        {
            await take(editor, step, ct);
            return Results.NoContent();
        });
}
