using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Reports;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.App;

/// <summary>
/// Home: the items low on stock, as the Low Stock report has them, and the purchase orders with goods still to come, those expected
/// first on top. Each is read only for whoever may see it.
/// </summary>
public sealed class HomeState : ScreenState
{
    private readonly IReportQueries _reports;
    private readonly IPurchaseOrderQueries _orders;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;

    public HomeState(IReportQueries reports, IPurchaseOrderQueries orders, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _reports = reports;
        _orders = orders;
        _user = user;
        _clock = clock;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
    }

    public ScreenCommand LoadCommand { get; }

    public bool CanSeeLowStock => _user.CanView(AccessArea.Reports);

    public bool CanSeeOrders => _user.CanView(AccessArea.PurchaseOrders);

    public TableRows<LowStockRow> LowStock { get; } = [];

    public TableRows<PurchaseOrderSummary> ToReceive { get; } = [];

    /// <summary>Whether <paramref name="order"/> was expected before today.</summary>
    public bool IsLate(PurchaseOrderSummary order) => order.ExpectedOn < DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    private async Task LoadAsync()
    {
        var lowStock = CanSeeLowStock ? _reports.LowStockAsync(CancellationToken.None) : Task.FromResult<IReadOnlyList<LowStockRow>>([]);
        var orders = CanSeeOrders ? _orders.ListAsync(CancellationToken.None) : Task.FromResult<IReadOnlyList<PurchaseOrderSummary>>([]);
        await Task.WhenAll(lowStock, orders);
        LowStock.ReplaceWith(await lowStock);
        ToReceive.ReplaceWith(
            [.. (await orders).Where(PurchaseOrdersState.IsUnreceived).OrderBy(o => o.ExpectedOn ?? DateOnly.MaxValue).ThenBy(o => o.OrderedOn).ThenBy(o => o.Id)]);
    }
}
