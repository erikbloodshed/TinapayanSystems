using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Reports;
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
}

/// <summary>
/// The Reports screen: the sales confirmed or completed over a period, by the day each order was taken: by day with their
/// VAT breakdown, by customer, by product, and the Senior Citizen and PWD sales book (SalesReports). This month to start
/// with; Run reads the period again, and Export writes the four tables into a workbook.
/// </summary>
public sealed class ReportsState : ScreenState
{
    private readonly ISalesOrderRepository _orders;
    private readonly TimeProvider _clock;

    public ReportsState(ISalesOrderRepository orders, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _orders = orders;
        _clock = clock;
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        _from = new DateOnly(today.Year, today.Month, 1);
        _to = today;
        _report = new SalesReport(_from, _to, [], [], [], []);
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        RunCommand = new ScreenCommand(() => RunSafelyAsync(LoadAsync));
        ExportCommand = new ScreenCommand(() => ExportToExcelAsync($"Sales {Report.From:yyyy-MM-dd} to {Report.To:yyyy-MM-dd}"), () => Report.Days.Count > 0);
        ThisMonthCommand = new ScreenCommand(() => SetPeriod(new DateOnly(Today.Year, Today.Month, 1), Today));
        LastMonthCommand = new ScreenCommand(() =>
        {
            var first = new DateOnly(Today.Year, Today.Month, 1).AddMonths(-1);
            return SetPeriod(first, first.AddMonths(1).AddDays(-1));
        });
        TodayCommand = new ScreenCommand(() => SetPeriod(Today, Today));
    }

    public static IReadOnlyList<Trees.Choice<ReportKind>> Kinds { get; } =
    [
        new(ReportKind.Daily, "By Day"),
        new(ReportKind.Customers, "By Customer"),
        new(ReportKind.Products, "By Product"),
        new(ReportKind.ScPwd, "Senior Citizen & PWD"),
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
        set => RaiseAndSetIfChanged(ref _kind, value);
    }

    private SalesReport _report;

    /// <summary>The tables, as the last Run read them.</summary>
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

    /// <summary>Runs as the screen opens: this month, or the period picked last.</summary>
    public ScreenCommand LoadCommand { get; }

    public ScreenCommand RunCommand { get; }

    public ScreenCommand ExportCommand { get; }

    public ScreenCommand ThisMonthCommand { get; }

    public ScreenCommand LastMonthCommand { get; }

    public ScreenCommand TodayCommand { get; }

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    private Task SetPeriod(DateOnly from, DateOnly to)
    {
        From = from;
        To = to;
        return RunCommand.ExecuteAsync();
    }

    private async Task LoadAsync()
    {
        SalesReports.EnsurePeriod(From, To);
        var orders = await _orders.GetMadeBetweenAsync(From, To, CancellationToken.None);
        Report = SalesReports.Of(orders, From, To);
    }
}
