using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>Stock Control: wastage reports and adjustments, count sheets, and transfers (docs/plan/server.md).</summary>
internal static class StockControlEndpoints
{
    public static IEndpointRouteBuilder MapStockControl(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/stock-control/choices", (IStockControlQueries queries, CancellationToken ct) => queries.GetChoicesAsync(ct)).RequireAuthorization();

        var adjustments = endpoints.MapGroup("/api/v1/stock-adjustments").RequireAuthorization();
        adjustments.MapGet("/", (AdjustmentKind kind, IStockAdjustmentQueries queries, CancellationToken ct) => queries.ListAsync(kind, ct));
        adjustments.MapGet("/{id:int}", (int id, IStockAdjustmentQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        adjustments.MapPost("/", async (StockAdjustmentSaveRequest request, IStockAdjustmentEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        adjustments.MapPost("/submit", async (StockAdjustmentSaveRequest request, IStockAdjustmentEditor editor, CancellationToken ct) => new IdResult(await editor.SubmitAsync(request, ct)));
        adjustments.MapPost("/approve", async (StockAdjustmentStep step, IStockAdjustmentEditor editor, CancellationToken ct) =>
        {
            await editor.ApproveAsync(step, ct);
            return Results.NoContent();
        });
        adjustments.MapPost("/decline", async (StockAdjustmentStep step, IStockAdjustmentEditor editor, CancellationToken ct) =>
        {
            await editor.DeclineAsync(step, ct);
            return Results.NoContent();
        });
        adjustments.MapDelete("/{id:int}", async (int id, IStockAdjustmentEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteAsync(id, ct);
            return Results.NoContent();
        });

        var counts = endpoints.MapGroup("/api/v1/count-sheets").RequireAuthorization();
        counts.MapGet("/", (ICountSheetQueries queries, CancellationToken ct) => queries.ListAsync(ct));
        counts.MapGet("/{id:int}", (int id, ICountSheetQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        counts.MapPost("/", async (CountSheetSaveRequest request, ICountSheetEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        counts.MapPost("/start", async (CountSheetSaveRequest request, ICountSheetEditor editor, CancellationToken ct) => new IdResult(await editor.StartAsync(request, ct)));
        counts.MapPost("/complete", async (CountSheetSaveRequest request, ICountSheetEditor editor, CancellationToken ct) => new IdResult(await editor.CompleteAsync(request, ct)));
        counts.MapPost("/cancel", async (CountSheetStep step, ICountSheetEditor editor, CancellationToken ct) =>
        {
            await editor.CancelAsync(step, ct);
            return Results.NoContent();
        });

        var transfers = endpoints.MapGroup("/api/v1/transfers").RequireAuthorization();
        transfers.MapGet("/", (IStockTransferQueries queries, CancellationToken ct) => queries.ListAsync(ct));
        transfers.MapGet("/{id:int}", (int id, IStockTransferQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        transfers.MapPost("/", async (StockTransferSaveRequest request, IStockTransferEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        transfers.MapPost("/post", async (StockTransferSaveRequest request, IStockTransferEditor editor, CancellationToken ct) => new IdResult(await editor.PostAsync(request, ct)));
        transfers.MapDelete("/{id:int}", async (int id, IStockTransferEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteAsync(id, ct);
            return Results.NoContent();
        });
        return endpoints;
    }
}
