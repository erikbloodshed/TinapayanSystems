using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Tests.Rules;

/// <summary>
/// A sales order's figures under Philippine rules: VAT-inclusive prices at 12%, a line's and the order's discounts, a Senior
/// Citizen's or PWD's line (VAT-exempt, then 20% off), VAT-exempt and zero-rated buyers, and the expanded withholding tax on
/// the sale net of VAT. Each worked out by hand in the test's comment.
/// </summary>
public class SalesOrderRulesTests
{
    [Test]
    public void A_vatable_line_for_a_regular_buyer_is_its_price_with_the_vat_its_twelve_percent_share()
    {
        var order = Order(Line(100m, 5m));

        // 500.00 / 1.12 = 446.428… → 446.43 VATable, and 53.57 VAT.
        SalesOrderRules.FiguresOf(order.Lines[0], order).Should().Be(new LineFigures(500m, 0m, 0m, 0m, 500m, 446.43m, 53.57m, 0m, 0m));
    }

    [Test]
    public void A_lines_discount_and_the_orders_are_taken_one_after_the_other()
    {
        var order = Order(Line(10m, 35m, discount: 10m));
        order.OrderDiscountPercent = 5m;

        // 1 − 0.90 × 0.95 = 14.5% of 350.00 = 50.75 off; 299.25 / 1.12 = 267.1875 → 267.19, and 32.06 VAT.
        SalesOrderRules.CombinedDiscount(10m, 5m).Should().Be(0.145m);
        SalesOrderRules.FiguresOf(order.Lines[0], order).Should().Be(new LineFigures(350m, 50.75m, 0m, 0m, 299.25m, 267.19m, 32.06m, 0m, 0m));
    }

    [Test]
    public void A_senior_citizens_line_is_vat_exempt_then_twenty_percent_off_and_takes_no_order_discount()
    {
        var order = Order(Line(2m, 35m, isScPwd: true));
        order.OrderDiscountPercent = 5m;

        // 70.00 / 1.12 = 62.50 without VAT (7.50 less), 20% of it 12.50 off: 50.00, all VAT-exempt.
        SalesOrderRules.FiguresOf(order.Lines[0], order).Should().Be(new LineFigures(70m, 0m, 7.5m, 12.5m, 50m, 0m, 0m, 50m, 0m));
    }

    [Test]
    public void A_vat_exempt_buyer_pays_the_price_without_vat_as_exempt_sales_and_a_zero_rated_one_as_zero_rated()
    {
        var exempt = Order(Line(100m, 5m));
        exempt.VatTreatment = VatTreatment.Exempt;
        var zeroRated = Order(Line(100m, 5m));
        zeroRated.VatTreatment = VatTreatment.ZeroRated;

        SalesOrderRules.FiguresOf(exempt.Lines[0], exempt).Should().Be(new LineFigures(500m, 0m, 53.57m, 0m, 446.43m, 0m, 0m, 446.43m, 0m));
        SalesOrderRules.FiguresOf(zeroRated.Lines[0], zeroRated).Should().Be(new LineFigures(500m, 0m, 53.57m, 0m, 446.43m, 0m, 0m, 0m, 446.43m));
    }

    [Test]
    public void A_product_that_isnt_vatable_is_exempt_sales_to_anyone_at_its_price()
    {
        var order = Order(Line(3m, 20m, isVatable: false));

        SalesOrderRules.FiguresOf(order.Lines[0], order).Should().Be(new LineFigures(60m, 0m, 0m, 0m, 60m, 0m, 0m, 60m, 0m));
    }

    [Test]
    public void The_withholding_tax_is_on_the_sale_net_of_vat_without_the_senior_citizens_lines_and_comes_off_the_amount_due()
    {
        var order = Order(Line(100m, 5m), Line(2m, 35m, isScPwd: true));
        order.WithholdingTaxPercent = 1m;

        // 1% of 446.43 = 4.4643 → 4.46; the senior's 50.00 has none. 550.00 less 4.46 is 545.54 due.
        SalesOrderRules.TotalsOf(order).Should().Be(new SalesOrderTotals
        {
            GrossAmount = 570m,
            DiscountAmount = 0m,
            LessVatAmount = 7.5m,
            ScPwdDiscountAmount = 12.5m,
            VatableSales = 446.43m,
            VatAmount = 53.57m,
            VatExemptSales = 50m,
            ZeroRatedSales = 0m,
            TotalAmount = 550m,
            WithholdingTaxAmount = 4.46m,
            AmountDue = 545.54m,
        });
    }

    [Test]
    public void Each_figure_rounds_half_a_centavo_away_from_zero_as_a_receipt_does()
    {
        var order = Order(Line(1m, 10.005m));

        SalesOrderRules.Money(0.125m).Should().Be(0.13m);
        SalesOrderRules.Money(-0.125m).Should().Be(-0.13m);
        SalesOrderRules.FiguresOf(order.Lines[0], order).Gross.Should().Be(10.01m, "half to the even digit would say 10.00");
    }

    [Test]
    public void Working_an_order_out_writes_each_lines_amount_and_the_totals_which_add_up_to_them()
    {
        var order = Order(Line(7m, 4.5m, discount: 3m), Line(11m, 35m), Line(1m, 120m, isScPwd: true));
        order.OrderDiscountPercent = 2.5m;
        order.WithholdingTaxPercent = 2m;

        SalesOrderRules.WorkOut(order);

        order.Lines.Sum(l => l.Amount).Should().Be(order.Totals.TotalAmount);
        (order.Totals.VatableSales + order.Totals.VatAmount + order.Totals.VatExemptSales + order.Totals.ZeroRatedSales).Should().Be(order.Totals.TotalAmount);
        (order.Totals.GrossAmount - order.Totals.DiscountAmount - order.Totals.LessVatAmount - order.Totals.ScPwdDiscountAmount).Should().Be(order.Totals.TotalAmount);
        order.Totals.AmountDue.Should().Be(order.Totals.TotalAmount - order.Totals.WithholdingTaxAmount);
    }

    [Test]
    [MethodDataSource(nameof(Refusals))]
    public void An_order_that_cant_be_saved_says_what_to_put_right(Action<SalesOrder> change, string message)
    {
        var order = Order(Line(1m, 5m));
        change(order);

        var save = () => SalesOrderRules.EnsureValid(order);

        save.Should().Throw<BusinessRuleException>().WithMessage(message);
    }

    public static IEnumerable<Func<(Action<SalesOrder>, string)>> Refusals()
    {
        yield return () => (o => o.CustomerId = 0, "Select the customer the order is for.");
        yield return () => (o => o.NeededOn = o.OrderDate.AddDays(-1), "The order is needed before it was taken*");
        yield return () => (o => o.Fulfillment = Fulfillment.Delivery, "A delivery needs the address it goes to.");
        yield return () => (o => o.WithholdingTaxPercent = 15.5m, "The withholding tax must be from 0 to 15%.");
        yield return () => (o => o.Lines[0].Quantity = 0m, "Pandesal's quantity must be above 0*");
        yield return () => (o => o.Lines[0].DiscountPercent = 101m, "Pandesal's discount must be from 0 to 100%.");
        yield return () => (o => { o.Lines[0].IsScPwd = true; o.Lines[0].DiscountPercent = 5m; }, "*Senior Citizen*");
        yield return () => (o => o.Lines[0].IsScPwd = true, "*card*");
        yield return () => (o => { o.Status = SalesOrderStatus.Confirmed; o.Lines.Clear(); }, "An order with no products cannot be confirmed*");
        yield return () => (o => o.Status = SalesOrderStatus.Cancelled, "Specify why the order is cancelled.");
    }

    [Test]
    public void A_draft_is_edited_then_confirmed_completed_or_cancelled_and_nothing_goes_back()
    {
        SalesOrderStatusRules.CanEdit(SalesOrderStatus.Draft).Should().BeTrue();
        SalesOrderStatusRules.CanEdit(SalesOrderStatus.Confirmed).Should().BeFalse();
        SalesOrderStatusRules.CanMove(SalesOrderStatus.Draft, SalesOrderStatus.Confirmed).Should().BeTrue();
        SalesOrderStatusRules.CanMove(SalesOrderStatus.Confirmed, SalesOrderStatus.Completed).Should().BeTrue();
        SalesOrderStatusRules.CanMove(SalesOrderStatus.Confirmed, SalesOrderStatus.Cancelled).Should().BeTrue();
        SalesOrderStatusRules.CanMove(SalesOrderStatus.Draft, SalesOrderStatus.Completed).Should().BeFalse("it is confirmed first");
        SalesOrderStatusRules.CanMove(SalesOrderStatus.Confirmed, SalesOrderStatus.Draft).Should().BeFalse();
        SalesOrderStatusRules.CanMove(SalesOrderStatus.Cancelled, SalesOrderStatus.Confirmed).Should().BeFalse();
        SalesOrderStatusRules.CanMove(SalesOrderStatus.Completed, SalesOrderStatus.Cancelled).Should().BeFalse();
    }

    [Test]
    public void A_customer_pays_their_own_price_where_they_have_one_and_the_list_price_elsewhere()
    {
        var pandesal = new Product { Id = 1, Name = "Pandesal", Price = 5m };
        var ensaymada = new Product { Id = 2, Name = "Ensaymada", Price = 35m };
        CustomerPrice[] theirs = [new() { ProductId = 1, Price = 4.5m }];

        ProductRules.PriceFor(pandesal, theirs).Should().Be(4.5m);
        ProductRules.PriceFor(ensaymada, theirs).Should().Be(35m);
    }

    [Test]
    public void The_forms_number_is_its_series_year_and_four_digits()
    {
        FormNumbers.Of(FormNumbers.SalesOrders, 2026, 7).Should().Be("SO-2026-0007");
        FormNumbers.Of(FormNumbers.SalesOrders, 2027, 12345).Should().Be("SO-2027-12345");
    }

    private static SalesOrder Order(params SalesOrderLine[] lines) => new()
    {
        CustomerId = 1,
        CustomerName = "Kainan sa Kanto",
        OrderDate = new DateOnly(2026, 12, 7),
        NeededOn = new DateOnly(2026, 12, 8),
        VatPercent = 12m,
        ScPwdDiscountPercent = 20m,
        ScPwdKind = null,
        Lines = [.. lines],
    };

    private static SalesOrderLine Line(decimal quantity, decimal price, decimal discount = 0m, bool isScPwd = false, bool isVatable = true) => new()
    {
        ProductId = 1,
        ProductCode = "PAN-001",
        ProductName = "Pandesal",
        Unit = "pc",
        IsVatable = isVatable,
        Quantity = quantity,
        UnitPrice = price,
        DiscountPercent = discount,
        IsScPwd = isScPwd,
    };
}
