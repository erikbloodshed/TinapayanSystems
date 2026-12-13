using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>The items (docs/plan/server.md).</summary>
internal static class ItemEndpoints
{
    public static IEndpointRouteBuilder MapItems(this IEndpointRouteBuilder endpoints)
    {
        var items = endpoints.MapGroup("/api/v1/items").RequireAuthorization();
        items.MapGet("/", (IItemQueries queries, CancellationToken ct) => queries.ListAsync(ct));
        items.MapGet("/{id:int}", (int id, IItemQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        items.MapGet("/choices", (IItemQueries queries, CancellationToken ct) => queries.GetChoicesAsync(ct));
        items.MapGet("/next-code/{categoryId:int}", (int categoryId, IItemQueries queries, CancellationToken ct) => queries.NextCodeAsync(categoryId, ct));
        items.MapPost("/", async (ItemSaveRequest request, IItemEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        items.MapPost("/rename", async (ItemRename rename, IItemEditor editor, CancellationToken ct) =>
        {
            await editor.RenameAsync(rename, ct);
            return Results.NoContent();
        });
        items.MapPost("/move", async (ItemMoves moves, IItemEditor editor, CancellationToken ct) =>
        {
            await editor.MoveAsync(moves, ct);
            return Results.NoContent();
        });
        endpoints.MapGet("/api/v1/suppliers/{id:int}/catalog", (int id, IItemQueries queries, CancellationToken ct) => queries.GetCatalogAsync(id, ct)).RequireAuthorization();
        return endpoints;
    }
}
