using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Reports;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Tests.Reports;

/// <summary>
/// The Reports screen's tables, worked out of saved orders: only the sales (confirmed or completed) of the period count, a
/// day's and a customer's figures are their orders' stored totals, and a product's and the Senior Citizen and PWD sales
/// book's are their lines' (12% VAT in the price, the SC/PWD discount on the price without VAT, EWT on the sale net of VAT).
/// </summary>
public class SalesReportsTests
{
    private static readonly DateOnly Monday = new(2026, 12, 7);
    private static readonly DateOnly Tuesday = new(2026, 12, 8);

    [Test]
    public void Only_the_periods_confirmed_and_completed_orders_are_sales()
    {
        SalesOrder[] orders =
        [
            Kainan("SO-2026-0001", Monday, SalesOrderStatus.Confirmed),
            Kainan("SO-2026-0002", Monday, SalesOrderStatus.Completed),
            Kainan(string.Empty, Monday, SalesOrderStatus.Draft),
            Kainan("SO-2026-0003", Monday, SalesOrderStatus.Cancelled),
            Kainan("SO-2026-0004", Tuesday, SalesOrderStatus.Confirmed),
        ];

        var report = SalesReports.Of(orders, Monday, Monday);

        report.Days.Should().ContainSingle().Which.Orders.Should().Be(2);
        report.Customers.Should().ContainSingle().Which.Orders.Should().Be(2);
    }

    [Test]
    public void A_days_row_keeps_the_vat_a_zero_rated_buyer_doesnt_pay_apart_from_the_senior_citizens_discount()
    {
        var report = SalesReports.Of([Kainan("SO-2026-0001", Monday), Nena("SO-2026-0002", Monday), Embassy("SO-2026-0003", Tuesday)], Monday, Tuesday);

        // Monday: Kainan's 100 Pandesal at 5.00 (500.00: 446.43 VATable, 53.57 VAT, 1% EWT 4.46) and Nena's 2 Ensaymada at
        // 35.00 as a Senior Citizen (70.00 / 1.12 = 62.50, 7.50 less VAT; 20% of 62.50 = 12.50 off; 50.00 VAT-exempt).
        // Tuesday: the embassy's 100 Pandesal, zero-rated: 500.00 / 1.12 = 446.43, 53.57 less VAT and no SC/PWD discount.
        report.Days.Should().Equal(
            new DailySalesRow(Monday, 2, 570m, 0m, 7.5m, 12.5m, 446.43m, 53.57m, 50m, 0m, 550m, 4.46m, 545.54m),
            new DailySalesRow(Tuesday, 1, 500m, 0m, 53.57m, 0m, 0m, 0m, 0m, 446.43m, 446.43m, 0m, 446.43m));
        report.Total.Should().Be(new DailySalesRow(Tuesday, 3, 1070m, 0m, 61.07m, 12.5m, 446.43m, 53.57m, 50m, 446.43m, 996.43m, 4.46m, 991.97m));
        foreach (var day in report.Days)
        {
            (day.Gross - day.Discounts - day.LessVat - day.ScPwdDiscount).Should().Be(day.Total);
            (day.VatableSales + day.Vat + day.VatExemptSales + day.ZeroRatedSales).Should().Be(day.Total);
        }
    }

    [Test]
    public void A_customers_row_totals_their_orders_most_first_by_the_name_their_latest_order_has()
    {
        var renamed = Kainan("SO-2026-0004", Tuesday);
        renamed.CustomerName = "Kainan sa Kanto Inc.";

        var report = SalesReports.Of([Kainan("SO-2026-0001", Monday), Nena("SO-2026-0002", Monday), Embassy("SO-2026-0003", Tuesday), renamed], Monday, Tuesday);

        // Kainan's two orders: 1,000.00 less 1% EWT of 892.86 (446.43 each) at 4.46 each, 991.08 due.
        report.Customers.Should().Equal(
            new CustomerSalesRow(1, "Kainan sa Kanto Inc.", 2, 1000m, 8.92m, 991.08m),
            new CustomerSalesRow(3, "Embassy of Japan", 1, 446.43m, 0m, 446.43m),
            new CustomerSalesRow(2, "Nena Cruz", 1, 50m, 0m, 50m));
    }

    [Test]
    public void A_products_row_totals_its_lines_with_the_senior_citizens_discount_among_the_discounts_and_the_vat_taken_off_apart()
    {
        var discounted = Kainan("SO-2026-0004", Tuesday);
        discounted.Lines[0].DiscountPercent = 10m;
        SalesOrderRules.WorkOut(discounted);

        var report = SalesReports.Of([Kainan("SO-2026-0001", Monday), Nena("SO-2026-0002", Monday), Embassy("SO-2026-0003", Tuesday), discounted], Monday, Tuesday);

        // Pandesal: 300 pieces, 1,500.00 gross; 50.00 off the discounted order's 500.00; 53.57 VAT off the embassy's;
        // 500.00 + 446.43 + 450.00 = 1,396.43. Ensaymada: Nena's 70.00 less 12.50 SC discount and 7.50 VAT, 50.00.
        report.Products.Should().Equal(
            new ProductSalesRow(1, "PAN-001", "Pandesal", "pc", 300m, 1500m, 50m, 53.57m, 1396.43m),
            new ProductSalesRow(2, "PAS-001", "Ensaymada", "pc", 2m, 70m, 12.5m, 7.5m, 50m));
        foreach (var product in report.Products)
        {
            (product.Gross - product.Discounts - product.LessVat).Should().Be(product.Amount);
        }
    }

    [Test]
    public void The_senior_citizen_and_pwd_book_has_each_order_with_their_card_and_only_their_own_lines()
    {
        var pwd = Order("SO-2026-0003", Tuesday, SalesOrderStatus.Confirmed, 4, "Jose Reyes", VatTreatment.Regular, Pandesal(10m), Ensaymada(1m, isScPwd: true));
        pwd.ScPwdKind = ScPwdKind.Pwd;
        pwd.ScPwdName = "Jose Reyes";
        pwd.ScPwdIdNumber = "PWD-0042";

        var report = SalesReports.Of([Kainan("SO-2026-0001", Monday), Nena("SO-2026-0002", Monday), pwd], Monday, Tuesday);

        // Jose's Ensaymada: 35.00 / 1.12 = 31.25, 3.75 less VAT; 20% of 31.25 = 6.25 off; 25.00. His Pandesal isn't his discount's.
        report.ScPwdSales.Should().Equal(
            new ScPwdSalesRow(Monday, "SO-2026-0002", "Senior Citizen", "Nena Cruz", "SC-12345", 70m, 7.5m, 12.5m, 50m),
            new ScPwdSalesRow(Tuesday, "SO-2026-0003", "PWD", "Jose Reyes", "PWD-0042", 35m, 3.75m, 6.25m, 25m));
    }

    [Test]
    public void A_period_runs_forward_and_covers_at_most_a_year_and_a_day()
    {
        var backwards = () => SalesReports.EnsurePeriod(Tuesday, Monday);
        var longest = () => SalesReports.EnsurePeriod(Monday, Monday.AddDays(SalesReports.MaxDays - 1));
        var tooLong = () => SalesReports.EnsurePeriod(Monday, Monday.AddDays(SalesReports.MaxDays));

        backwards.Should().Throw<BusinessRuleException>().WithMessage("The period ends before it starts*");
        longest.Should().NotThrow();
        tooLong.Should().Throw<BusinessRuleException>().WithMessage("A report covers at most 366 days*");
    }

    private static SalesOrder Kainan(string number, DateOnly day, SalesOrderStatus status = SalesOrderStatus.Confirmed)
    {
        var order = Order(number, day, status, 1, "Kainan sa Kanto", VatTreatment.Regular, Pandesal(100m));
        order.WithholdingTaxPercent = 1m;
        SalesOrderRules.WorkOut(order);
        return order;
    }

    private static SalesOrder Nena(string number, DateOnly day)
    {
        var order = Order(number, day, SalesOrderStatus.Completed, 2, "Nena Cruz", VatTreatment.Regular, Ensaymada(2m, isScPwd: true));
        order.ScPwdKind = ScPwdKind.SeniorCitizen;
        order.ScPwdName = "Nena Cruz";
        order.ScPwdIdNumber = "SC-12345";
        SalesOrderRules.WorkOut(order);
        return order;
    }

    private static SalesOrder Embassy(string number, DateOnly day) =>
        Order(number, day, SalesOrderStatus.Confirmed, 3, "Embassy of Japan", VatTreatment.ZeroRated, Pandesal(100m));

    private static SalesOrder Order(string number, DateOnly day, SalesOrderStatus status, int customerId, string customer, VatTreatment vat, params SalesOrderLine[] lines)
    {
        var order = new SalesOrder
        {
            Number = number,
            OrderDate = day,
            NeededOn = day,
            Status = status,
            CustomerId = customerId,
            CustomerName = customer,
            VatTreatment = vat,
            VatPercent = 12m,
            ScPwdDiscountPercent = 20m,
            Lines = [.. lines],
        };
        SalesOrderRules.WorkOut(order);
        return order;
    }

    private static SalesOrderLine Pandesal(decimal quantity) => new()
    {
        ProductId = 1,
        ProductCode = "PAN-001",
        ProductName = "Pandesal",
        Unit = "pc",
        IsVatable = true,
        Quantity = quantity,
        UnitPrice = 5m,
    };

    private static SalesOrderLine Ensaymada(decimal quantity, bool isScPwd = false) => new()
    {
        ProductId = 2,
        ProductCode = "PAS-001",
        ProductName = "Ensaymada",
        Unit = "pc",
        IsVatable = true,
        Quantity = quantity,
        UnitPrice = 35m,
        IsScPwd = isScPwd,
    };
}
