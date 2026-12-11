using System.Globalization;
using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.Reports;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.Reports;

/// <summary>IReportQueries over the wire: <c>/api/v1/reports</c>.</summary>
public sealed class ReportQueriesClient(ServerConnection server) : IReportQueries
{
    public Task<IReadOnlyList<ReportItemChoice>> ItemsAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/reports/items", ReportsWireJson.Default.IReadOnlyListReportItemChoice, cancellationToken);

    public Task<IReadOnlyList<StockOnHandRow>> StockOnHandAsync(DateOnly asOf, CancellationToken cancellationToken) =>
        server.GetAsync($"/api/v1/reports/stock-on-hand?asOf={Day(asOf)}", ReportsWireJson.Default.IReadOnlyListStockOnHandRow, cancellationToken);

    public Task<StockCardReport> StockCardAsync(int itemId, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        server.GetAsync(
            FormattableString.Invariant($"/api/v1/reports/stock-card/{itemId}?from={Day(from)}&to={Day(to)}"), ReportsWireJson.Default.StockCardReport, cancellationToken);

    public Task<IReadOnlyList<ConsumptionRow>> ConsumptionAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        server.GetAsync($"/api/v1/reports/consumption?from={Day(from)}&to={Day(to)}", ReportsWireJson.Default.IReadOnlyListConsumptionRow, cancellationToken);

    public Task<IReadOnlyList<LowStockRow>> LowStockAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/reports/low-stock", ReportsWireJson.Default.IReadOnlyListLowStockRow, cancellationToken);

    public Task<IReadOnlyList<ExpiringRow>> ExpiringAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/reports/expiring", ReportsWireJson.Default.IReadOnlyListExpiringRow, cancellationToken);

    public Task<IReadOnlyList<OrderStatusRow>> PurchaseOrderStatusAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/reports/purchase-order-status", ReportsWireJson.Default.IReadOnlyListOrderStatusRow, cancellationToken);

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
