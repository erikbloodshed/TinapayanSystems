using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>Purchase orders, Reorder Stock, the approvals waiting and returns to the supplier (docs/plan/server.md).</summary>
internal static class PurchasingEndpoints
{
    public static IEndpointRouteBuilder MapPurchasing(this IEndpointRouteBuilder endpoints)
    {
        var orders = endpoints.MapGroup("/api/v1/purchase-orders").RequireAuthorization();
        orders.MapGet("/", (IPurchaseOrderQueries queries, CancellationToken ct) => queries.ListAsync(ct));
        orders.MapGet("/{id:int}", (int id, IPurchaseOrderQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        orders.MapGet("/choices", (IPurchaseOrderQueries queries, CancellationToken ct) => queries.GetChoicesAsync(ct));
        orders.MapGet("/reorder", (IPurchaseOrderQueries queries, CancellationToken ct) => queries.ReorderAsync(ct));
        orders.MapPost("/", async (PurchaseOrderSaveRequest request, IPurchaseOrderEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        orders.MapPost("/submit", async (PurchaseOrderSaveRequest request, IPurchaseOrderEditor editor, CancellationToken ct) => new IdResult(await editor.SubmitAsync(request, ct)));
        MapStep(orders, "/approve", (editor, step, ct) => editor.ApproveAsync(step, ct));
        MapStep(orders, "/decline", (editor, step, ct) => editor.DeclineAsync(step, ct));
        MapStep(orders, "/place", (editor, step, ct) => editor.PlaceAsync(step, ct));
        MapStep(orders, "/close-short", (editor, step, ct) => editor.CloseShortAsync(step, ct));
        MapStep(orders, "/cancel", (editor, step, ct) => editor.CancelAsync(step, ct));
        orders.MapDelete("/{id:int}", async (int id, IPurchaseOrderEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteAsync(id, ct);
            return Results.NoContent();
        });
        orders.MapGet("/{id:int}/stock", (int id, IPurchaseOrderStockEditor editor, CancellationToken ct) => editor.GetAsync(id, ct));
        orders.MapPost("/drafts", async (PurchaseOrderStockRequest request, IPurchaseOrderStockEditor editor, CancellationToken ct) =>
        {
            await editor.SaveAsync(request, ct);
            return Results.NoContent();
        });
        orders.MapPost("/receive", async (PurchaseOrderStockRequest request, IPurchaseOrderStockEditor editor, CancellationToken ct) =>
            new TextResult(await editor.ReceiveAsync(request, ct)));
        orders.MapPost("/return", async (PurchaseOrderStockRequest request, IPurchaseOrderStockEditor editor, CancellationToken ct) =>
            new TextResult(await editor.ReturnAsync(request, ct)));
        orders.MapPost("/make", (MakeOrdersRequest request, IPurchaseOrderEditor editor, CancellationToken ct) => editor.MakeOrdersAsync(request, ct));
        endpoints.MapGet("/api/v1/approvals", (IApprovalQueries queries, CancellationToken ct) => queries.GetWaitingAsync(ct)).RequireAuthorization();

        var returns = endpoints.MapGroup("/api/v1/supplier-returns").RequireAuthorization();
        returns.MapGet("/", (ISupplierReturnQueries queries, CancellationToken ct) => queries.ListAsync(ct));
        returns.MapGet("/{id:int}", (int id, ISupplierReturnQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        returns.MapGet("/choices", (ISupplierReturnQueries queries, CancellationToken ct) => queries.GetChoicesAsync(ct));
        returns.MapPost("/", async (SupplierReturnSaveRequest request, ISupplierReturnEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        returns.MapPost("/post", async (SupplierReturnSaveRequest request, ISupplierReturnEditor editor, CancellationToken ct) => new IdResult(await editor.PostAsync(request, ct)));
        returns.MapDelete("/{id:int}", async (int id, ISupplierReturnEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteAsync(id, ct);
            return Results.NoContent();
        });
        return endpoints;
    }

    private static void MapStep(RouteGroupBuilder group, string path, Func<IPurchaseOrderEditor, PurchaseOrderStep, CancellationToken, Task> take) =>
        group.MapPost(path, async (PurchaseOrderStep step, IPurchaseOrderEditor editor, CancellationToken ct) =>
        {
            await take(editor, step, ct);
            return Results.NoContent();
        });
}
