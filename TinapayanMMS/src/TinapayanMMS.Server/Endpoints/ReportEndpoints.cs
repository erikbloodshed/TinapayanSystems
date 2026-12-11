using TinapayanMMS.UseCases.Reports;

namespace TinapayanMMS.Server.Endpoints;

/// <summary>The reports, each read whole (docs/plan/server.md); days as yyyy-MM-dd.</summary>
internal static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReports(this IEndpointRouteBuilder endpoints)
    {
        var reports = endpoints.MapGroup("/api/v1/reports").RequireAuthorization();
        reports.MapGet("/items", (IReportQueries queries, CancellationToken ct) => queries.ItemsAsync(ct));
        reports.MapGet("/stock-on-hand", (DateOnly asOf, IReportQueries queries, CancellationToken ct) => queries.StockOnHandAsync(asOf, ct));
        reports.MapGet("/stock-card/{itemId:int}", (int itemId, DateOnly from, DateOnly to, IReportQueries queries, CancellationToken ct) =>
            queries.StockCardAsync(itemId, from, to, ct));
        reports.MapGet("/consumption", (DateOnly from, DateOnly to, IReportQueries queries, CancellationToken ct) => queries.ConsumptionAsync(from, to, ct));
        reports.MapGet("/low-stock", (IReportQueries queries, CancellationToken ct) => queries.LowStockAsync(ct));
        reports.MapGet("/expiring", (IReportQueries queries, CancellationToken ct) => queries.ExpiringAsync(ct));
        reports.MapGet("/purchase-order-status", (IReportQueries queries, CancellationToken ct) => queries.PurchaseOrderStatusAsync(ct));
        return endpoints;
    }
}
