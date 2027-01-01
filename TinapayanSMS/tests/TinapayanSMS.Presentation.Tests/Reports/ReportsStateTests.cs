using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Infrastructure.Repositories;
using TinapayanSMS.Presentation.Reports;
using TinapayanSMS.Presentation.Tests.Fixtures;
using TinapayanSMS.Tests.Common.Fixtures;

namespace TinapayanSMS.Presentation.Tests.Reports;

/// <summary>
/// The Reports screen: this month to start with, Today, Last Month and a period typed then run, a period that can't be
/// refused in words with the last tables kept, and a workbook named for the period its tables are of.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ReportsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    // Monday 7 December 2026, 9:00 AM.
    private readonly TestClock _clock = new(new DateTime(2026, 12, 7, 9, 0, 0));

    private static readonly DateOnly Today = new(2026, 12, 7);
    private static readonly DateOnly LastDayOfNovember = new(2026, 11, 30);

    [Test]
    public Task The_screen_opens_on_this_months_sales_and_last_month_reads_novembers() => UiThread.RunAsync(async () =>
    {
        await SalesAsync();
        var reports = Create();

        await reports.LoadCommand.ExecuteAsync();
        await Settle.UntilAsync(reports, () => reports.Report.Days.Count > 0);
        var opened = (reports.From, reports.To, reports.Report.Days.Select(d => (d.Day, d.Orders, d.Total)).ToList());
        await reports.LastMonthCommand.ExecuteAsync();

        opened.Should().Be((new DateOnly(2026, 12, 1), Today, opened.Item3));
        opened.Item3.Should().Equal((Today, 1, 450m));
        (reports.From, reports.To).Should().Be((new DateOnly(2026, 11, 1), LastDayOfNovember));
        reports.Report.Days.Select(d => (d.Day, d.Orders, d.Total)).Should().Equal((LastDayOfNovember, 1, 50m));
        reports.ErrorMessage.Should().BeNull();
    });

    [Test]
    public Task A_period_that_ends_before_it_starts_is_refused_and_the_last_tables_stay() => UiThread.RunAsync(async () =>
    {
        await SalesAsync();
        var reports = Create();
        await reports.TodayCommand.ExecuteAsync();

        reports.From = Today.AddDays(1);
        await reports.RunCommand.ExecuteAsync();

        reports.ErrorMessage.Should().StartWith("The period ends before it starts");
        (reports.Report.From, reports.Report.To, reports.Report.Days.Count).Should().Be((Today, Today, 1));
    });

    [Test]
    public Task The_workbook_is_named_for_the_period_its_tables_are_of_not_dates_typed_since() => UiThread.RunAsync(async () =>
    {
        await SalesAsync();
        var reports = Create();
        string? title = null;
        using var saving = reports.ExportToExcel.RegisterHandler(export =>
        {
            title = export.Input;
            export.SetOutput(@"C:\Reports\Sales.xlsx");
        });
        await reports.TodayCommand.ExecuteAsync();

        reports.From = new DateOnly(2026, 11, 1);
        await reports.ExportCommand.ExecuteAsync();

        title.Should().Be("Sales 2026-12-07 to 2026-12-07");
        reports.SuccessMessage.Should().Be(@"Saved Sales.xlsx in C:\Reports.");
    });

    [Test]
    public Task There_is_nothing_to_export_from_a_period_with_no_sales() => UiThread.RunAsync(async () =>
    {
        await SalesAsync();
        var reports = Create();

        reports.From = new DateOnly(2026, 10, 1);
        reports.To = new DateOnly(2026, 10, 31);
        await reports.RunCommand.ExecuteAsync();

        reports.Report.Days.Should().BeEmpty();
        reports.ExportCommand.CanExecute().Should().BeFalse();
    });

    [Test]
    public Task Production_for_tomorrow_adds_up_its_orders_and_keeps_whats_made_typed() => UiThread.RunAsync(async () =>
    {
        await TomorrowsOrdersAsync();
        var reports = Create();
        reports.Kind = ReportKind.Production;
        await reports.TomorrowCommand.ExecuteAsync();
        var pandesal = reports.Production.Days.Single().Made.Single();
        (pandesal.Day, pandesal.Product, pandesal.Ordered, pandesal.Orders.Count).Should().Be((Tomorrow, "Pandesal", 500m, 2), "the draft is not made for");

        await reports.SetProducedAsync(pandesal, 300m);

        reports.ErrorMessage.Should().BeNull();
        reports.SuccessMessage.Should().Be("Pandesal for 12/08/2026: 300 of 500 pc made, 200 still to make.");
        var reread = Create();
        await reread.TomorrowCommand.ExecuteAsync();
        reread.Production.Days.Single().Made.Single().Should().Match<ApplicationCore.Reports.ProductionProductRow>(p => p.Produced == 300m && p.StillToMake == 200m);
        reports.Production.Days.Single().NotMade.Select(p => (p.Product, p.Ordered)).Should().Equal(("Ensaymada", 12m));
    });

    [Test]
    public Task Whats_made_typed_over_a_count_typed_on_another_pc_since_is_refused_and_theirs_shows() => UiThread.RunAsync(async () =>
    {
        await TomorrowsOrdersAsync();
        var here = Create();
        var there = Create();
        await here.TomorrowCommand.ExecuteAsync();
        await there.TomorrowCommand.ExecuteAsync();
        await there.SetProducedAsync(there.Production.Days.Single().Made.Single(), 300m);

        await here.SetProducedAsync(here.Production.Days.Single().Made.Single(), 250m);

        here.ErrorMessage.Should().StartWith("Another user entered what is made of Pandesal for 12/08/2026 since you ran the report");
        here.Production.Days.Single().Made.Single().Produced.Should().Be(300m);
    });

    [Test]
    public Task The_production_workbook_is_named_for_its_period_and_exported_only_with_orders_to_make() => UiThread.RunAsync(async () =>
    {
        await TomorrowsOrdersAsync();
        var reports = Create();
        string? title = null;
        using var saving = reports.ExportToExcel.RegisterHandler(export =>
        {
            title = export.Input;
            export.SetOutput(@"C:\Reports\Production.xlsx");
        });
        await reports.TodayCommand.ExecuteAsync();
        reports.Kind = ReportKind.Production;
        var exportableToday = reports.ExportCommand.CanExecute();

        await reports.TomorrowCommand.ExecuteAsync();
        await reports.ExportCommand.ExecuteAsync();

        exportableToday.Should().BeFalse("nothing is needed today");
        title.Should().Be("Production 2026-12-08 to 2026-12-08");
    });

    private static readonly DateOnly Tomorrow = Today.AddDays(1);

    /// <summary>
    /// Orders taken today for tomorrow: Kainan's 300 Pandesal and 12 Ensaymada (not made here: no RMS product), Nena's
    /// 200 Pandesal, and a draft of 50 Pandesal, which isn't made for.
    /// </summary>
    private async Task TomorrowsOrdersAsync()
    {
        var (pandesal, ensaymada, business, senior) = await AddBusinessAsync();
        var orders = new SalesOrderRepository(CreateDbContextFactory(), _clock);
        var kainan = Order(business, Today, SalesOrderStatus.Confirmed, Line(pandesal, 300m, 4.5m));
        var ensaymadas = Line(ensaymada, 12m, 35m);
        ensaymadas.SortOrder = 2;
        kainan.Lines.Add(ensaymadas);
        kainan.NeededOn = Tomorrow;
        var nena = Order(senior, Today, SalesOrderStatus.Confirmed, Line(pandesal, 200m, 5m));
        nena.NeededOn = Tomorrow;
        var draft = Order(business, Today, SalesOrderStatus.Draft, Line(pandesal, 50m, 4.5m));
        draft.NeededOn = Tomorrow;
        foreach (var order in new[] { kainan, nena, draft })
        {
            await orders.SaveAsync(order, Cancellation);
        }

    }

    private ReportsState Create() => new(
        new SalesOrderRepository(CreateDbContextFactory(), _clock), new ProductionCountRepository(CreateDbContextFactory(), _clock), _clock, new LoggerConfiguration().CreateLogger());

    /// <summary>
    /// Kainan's 100 Pandesal at ₱4.50 today (450.00), Nena's Ensaymada as a Senior Citizen on the last of November (70.00 / 1.12
    /// = 62.50, less 20%: 50.00), and a draft today, which isn't a sale.
    /// </summary>
    private async Task SalesAsync()
    {
        var (pandesal, ensaymada, business, senior) = await AddBusinessAsync();
        var orders = new SalesOrderRepository(CreateDbContextFactory(), _clock);
        await orders.SaveAsync(Order(business, Today, SalesOrderStatus.Confirmed, Line(pandesal, 100m, 4.5m)), Cancellation);
        await orders.SaveAsync(Order(business, Today, SalesOrderStatus.Draft, Line(pandesal, 7m, 4.5m)), Cancellation);
        var nena = Order(senior, LastDayOfNovember, SalesOrderStatus.Confirmed, Line(ensaymada, 2m, 35m, isScPwd: true));
        (nena.ScPwdKind, nena.ScPwdName, nena.ScPwdIdNumber) = (ScPwdKind.SeniorCitizen, "Nena Cruz", "SC-12345");
        await orders.SaveAsync(nena, Cancellation);
    }

    private static SalesOrder Order(Customer customer, DateOnly day, SalesOrderStatus status, SalesOrderLine line) => new()
    {
        CustomerId = customer.Id, Status = status, OrderDate = day, NeededOn = day, VatPercent = 12m, ScPwdDiscountPercent = 20m, Lines = [line],
    };

    private static SalesOrderLine Line(Product product, decimal quantity, decimal price, bool isScPwd = false) => new()
    {
        SortOrder = 1, ProductId = product.Id, ProductCode = product.Code, ProductName = product.Name, Unit = "pc", IsVatable = true, RmsProductId = product.RmsProductId,
        Quantity = quantity, UnitPrice = price, IsScPwd = isScPwd,
    };
}
