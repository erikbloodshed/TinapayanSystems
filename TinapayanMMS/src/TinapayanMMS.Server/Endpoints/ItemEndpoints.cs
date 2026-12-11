using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Rms;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>The items, their import from TinapayanRMS, and Settings → TinapayanRMS (docs/plan/server.md).</summary>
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
        items.MapGet("/rms", (IRmsItemImport import, CancellationToken ct) => import.ListAsync(ct));
        items.MapPost("/rms", (RmsImportRequest request, IRmsItemImport import, CancellationToken ct) => import.ImportAsync(request, ct));
        endpoints.MapGet("/api/v1/suppliers/{id:int}/catalog", (int id, IItemQueries queries, CancellationToken ct) => queries.GetCatalogAsync(id, ct)).RequireAuthorization();

        var rms = endpoints.MapGroup("/api/v1/settings/rms").RequireAuthorization();
        rms.MapGet("/", (IRmsSettingsEditor editor, CancellationToken ct) => editor.GetAsync(ct));
        rms.MapPut("/", async (RmsSettingsSave settings, IRmsSettingsEditor editor, CancellationToken ct) =>
        {
            await editor.SaveAsync(settings, ct);
            return Results.NoContent();
        });
        rms.MapPost("/test", (IRmsSettingsEditor editor, CancellationToken ct) => editor.TestAsync(ct));
        return endpoints;
    }
}
