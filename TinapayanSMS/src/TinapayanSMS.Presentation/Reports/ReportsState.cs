using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Reports;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.SalesOrders;
using TinapayanSMS.Presentation.Shared;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.Reports;

/// <summary>Which of the Reports screen's tables shows.</summary>
public enum ReportKind
{
    Daily,
    Customers,
    Products,
    ScPwd,
    Production,
}

/// <summary>
/// The Reports screen: the sales confirmed or completed over a period, by the day each order was taken: by day with their
/// VAT breakdown, by customer, by product, and the Senior Citizen and PWD sales book (SalesReports); and the Production
/// report, the orders to make over the period by the day they're needed, added up product by product, with what's been
/// made of each so far, typed on it (ProductionReports). This month to start with; Run reads the period again, and Export
/// writes the four sales tables into a workbook, or the Production report into one of its own.
/// </summary>
public sealed class ReportsState : ScreenState
{
    private readonly ISalesOrderRepository _orders;
    private readonly IProductionCountRepository _counts;
    private readonly TimeProvider _clock;

    public ReportsState(ISalesOrderRepository orders, IProductionCountRepository counts, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _orders = orders;
        _counts = counts;
        _clock = clock;
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        _from = new DateOnly(today.Year, today.Month, 1);
        _to = today;
        _report = new SalesReport(_from, _to, [], [], [], []);
        _production = ProductionReport.Empty(_from, _to);
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        RunCommand = new ScreenCommand(() => RunSafelyAsync(LoadAsync));
        ExportCommand = new ScreenCommand(
            () => ExportToExcelAsync(Kind == ReportKind.Production
                ? $"Production {Production.From:yyyy-MM-dd} to {Production.To:yyyy-MM-dd}"
                : $"Sales {Report.From:yyyy-MM-dd} to {Report.To:yyyy-MM-dd}"),
            () => Kind == ReportKind.Production ? Production.Days.Count > 0 : Report.Days.Count > 0);
        ThisMonthCommand = new ScreenCommand(() => SetPeriod(new DateOnly(Today.Year, Today.Month, 1), Today));
        LastMonthCommand = new ScreenCommand(() =>
        {
            var first = new DateOnly(Today.Year, Today.Month, 1).AddMonths(-1);
            return SetPeriod(first, first.AddMonths(1).AddDays(-1));
        });
        TodayCommand = new ScreenCommand(() => SetPeriod(Today, Today));
        TomorrowCommand = new ScreenCommand(() => SetPeriod(Today.AddDays(1), Today.AddDays(1)));
    }

    public static IReadOnlyList<Trees.Choice<ReportKind>> Kinds { get; } =
    [
        new(ReportKind.Daily, "By Day"),
        new(ReportKind.Customers, "By Customer"),
        new(ReportKind.Products, "By Product"),
        new(ReportKind.ScPwd, "Senior Citizen & PWD"),
        new(ReportKind.Production, "Production"),
    ];

    private DateOnly _from;

    public DateOnly From
    {
        get => _from;
        set => RaiseAndSetIfChanged(ref _from, value);
    }

    private DateOnly _to;

    public DateOnly To
    {
        get => _to;
        set => RaiseAndSetIfChanged(ref _to, value);
    }

    private ReportKind _kind;

    public ReportKind Kind
    {
        get => _kind;
        set
        {
            if (RaiseAndSetIfChanged(ref _kind, value))
            {
                ExportCommand.Refresh();
            }
        }
    }

    private SalesReport _report;

    /// <summary>The sales tables, as the last Run read them.</summary>
    public SalesReport Report
    {
        get => _report;
        private set
        {
            if (RaiseAndSetIfChanged(ref _report, value))
            {
                ExportCommand.Refresh();
            }
        }
    }

    private ProductionReport _production;

    /// <summary>The Production report, as the last Run, or the last count typed, read it.</summary>
    public ProductionReport Production
    {
        get => _production;
        private set
        {
            if (RaiseAndSetIfChanged(ref _production, value))
            {
                ExportCommand.Refresh();
            }
        }
    }

    /// <summary>Runs as the screen opens: this month, or the period picked last.</summary>
    public ScreenCommand LoadCommand { get; }

    public ScreenCommand RunCommand { get; }

    /// <summary>Export to Excel: the four sales tables, or with Production picked, the Production report.</summary>
    public ScreenCommand ExportCommand { get; }

    public ScreenCommand ThisMonthCommand { get; }

    public ScreenCommand LastMonthCommand { get; }

    public ScreenCommand TodayCommand { get; }

    /// <summary>Tomorrow: what Production is mostly looked at for.</summary>
    public ScreenCommand TomorrowCommand { get; }

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    /// <summary>
    /// What's been made of <paramref name="row"/>'s product for its day so far, typed: saved over the count the report
    /// read, and the report read again. One typed on another PC since is refused, and the report then shows theirs.
    /// </summary>
    public Task SetProducedAsync(ProductionProductRow row, decimal produced) => RunSafelyAsync(async () =>
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!row.IsMadeHere || produced == row.Produced)
        {
            return;
        }

        var name = $"{row.Product} for {DateText.Of(row.Day)}";
        try
        {
            await _counts.SetAsync(row.Day, row.ProductId, row.Unit, produced, row.Version, name, CancellationToken.None);
        }
        finally
        {
            // Saved or refused, the report shows what's saved now: the box typed into goes back to it on a refusal.
            await LoadProductionAsync(Production.From, Production.To);
        }

        SuccessMessage = $"{name}: {MadeText(produced, row.Ordered, row.Unit)}";
    });

    /// <summary>"300 of 500 pcs made, 200 still to make.", "All 500 pcs made.", "520 pcs made, 20 over the orders."</summary>
    public static string MadeText(decimal produced, decimal ordered, string unit) =>
        produced < ordered ? $"{Quantity(produced)} of {Quantity(ordered)} {unit} made, {Quantity(ordered - produced)} still to make."
        : produced == ordered ? $"All {Quantity(ordered)} {unit} made."
        : $"{Quantity(produced)} {unit} made, {Quantity(produced - ordered)} over the orders.";

    /// <summary>A quantity as the reports show one: 1,250 or 2.5.</summary>
    public static string Quantity(decimal quantity) => quantity.ToString("#,0.##", CultureInfo.CurrentCulture);

    /// <summary>When an order's needed, as its form says it: "9:00 AM", or "Any time".</summary>
    public static string NeededAtText(TimeOnly? at) => at is { } time ? DateText.TimeOf(DateTime.Today.Add(time.ToTimeSpan())) : "Any time";

    /// <summary>"Pickup" or "Delivery", as the order's form says it.</summary>
    public static string FulfillmentText(Fulfillment fulfillment) =>
        SalesOrderText.Fulfillments.FirstOrDefault(f => f.Value == fulfillment)?.Text ?? fulfillment.ToString();

    private Task SetPeriod(DateOnly from, DateOnly to)
    {
        From = from;
        To = to;
        return RunCommand.ExecuteAsync();
    }

    private async Task LoadAsync()
    {
        SalesReports.EnsurePeriod(From, To);
        var (from, to) = (From, To);
        var orders = await _orders.GetMadeBetweenAsync(from, to, CancellationToken.None);
        Report = SalesReports.Of(orders, from, to);
        await LoadProductionAsync(from, to);
    }

    private async Task LoadProductionAsync(DateOnly from, DateOnly to)
    {
        var orders = await _orders.GetNeededBetweenAsync(from, to, CancellationToken.None);
        var counts = await _counts.GetBetweenAsync(from, to, CancellationToken.None);
        Production = ProductionReports.Of(orders, counts, from, to);
    }
}
