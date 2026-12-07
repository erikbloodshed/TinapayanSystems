using AwesomeAssertions;
using Serilog;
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

    private ReportsState Create() => new(new SalesOrderRepository(CreateDbContextFactory(), _clock), _clock, new LoggerConfiguration().CreateLogger());

    /// <summary>
    /// Kainan's 100 Pandesal at ₱4.50 today (450.00), Nena's Ensaymada as a Senior Citizen on the last of November (70.00 / 1.12
    /// = 62.50, less 20%: 50.00), and a draft today, which isn't a sale.
    /// </summary>
    private async Task SalesAsync()
    {
        var (pandesal, ensaymada, business, senior) = await AddShopAsync();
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
        SortOrder = 1, ProductId = product.Id, ProductCode = product.Code, ProductName = product.Name, Unit = "pc", IsVatable = true,
        Quantity = quantity, UnitPrice = price, IsScPwd = isScPwd,
    };
}
