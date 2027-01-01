using AwesomeAssertions;
using TinapayanSMS.Components.Printing;
using TinapayanSMS.Components.Tests.Fixtures;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.SalesOrders;

namespace TinapayanSMS.Components.Tests.Printing;

/// <summary>A sales order on paper, with its prices, and the slip that goes with its goods, with none.</summary>
public class SalesOrderPrintoutsTests
{
    private static readonly DateTime PrintedAt = new(2026, 12, 7, 14, 30, 0);

    [Test]
    public async Task An_order_prints_as_saved_with_its_customer_lines_totals_and_VAT()
    {
        await using var context = AppServices.NewContext();

        var printed = context.Render<SalesOrderSheet>(parameters => parameters.Add(p => p.Printout, Printout(SalesOrderStatus.Confirmed)));

        printed.Find("h1").TextContent.Should().Be("Sales Order SO-2026-0001");
        printed.Find(".print-title .print-muted").TextContent.Should().Be("Printed 12/07/2026 2:30 PM");
        printed.FindAll(".print-mark").Should().BeEmpty();
        printed.FindAll(".print-fields td").Select(td => td.TextContent).Should().Equal(
            "Kainan sa Kanto", "12/07/2026", "12 Rizal St.", "12/08/2026 8:00 AM", "123-456-789-000", "30 days", "PO 88", "Delivery to 12 Rizal St., back door");
        Rows(printed, "section:nth-of-type(2) tbody tr").Should().Equal(
            "PAN-001|Pandesal|1,200|pc|4.50|10%|4,860.00",
            "DRK-001|Bottled Water (VAT-exempt)|2.5|case|200.00||500.00",
            "PAS-001|Ensaymada|2|pc|35.00|SC/PWD|50.00");
        Rows(printed, ".print-totals tr").Should().Equal(
            "Gross|5,970.00", "Less discounts|-540.00", "Less VAT|-7.50", "Less SC/PWD discount|-12.50", "Total|5,410.00", "Less withholding tax|-43.39", "Amount Due|5,366.61");
        Rows(printed, ".print-vat tr").Should().Equal("VATable sales|4,339.29", "VAT|520.71", "VAT-exempt sales|550.00", "Zero-rated sales|0.00");
        printed.FindAll(".print-small").Select(p => p.TextContent).Should().Equal(
            "Senior Citizen: Nena Cruz, ID SC-12345", "Notes: Ring twice", "Prices include VAT where it applies. This is not an official receipt or invoice.");
    }

    [Test]
    public async Task What_doesnt_apply_to_an_order_is_left_off()
    {
        await using var context = AppServices.NewContext();
        var order = Order(SalesOrderStatus.Confirmed);
        (order.ScPwdKind, order.Notes, order.Fulfillment, order.NeededAt, order.PaymentTermsDays) = (null, null, Fulfillment.Pickup, null, 0);
        order.Totals = new SalesOrderTotals { GrossAmount = 100m, TotalAmount = 100m, AmountDue = 100m, ZeroRatedSales = 100m };

        var printed = context.Render<SalesOrderSheet>(parameters => parameters.Add(p => p.Printout, new SalesOrderPrintout(order, PrintedAt)));

        Rows(printed, ".print-totals tr").Should().Equal("Gross|100.00", "Total|100.00", "Amount Due|100.00");
        printed.FindAll(".print-fields td").Select(td => td.TextContent).Should().Contain(["12/08/2026", "Cash on delivery", "Pickup"]);
        printed.FindAll(".print-small").Should().ContainSingle();
    }

    [Test]
    [Arguments(SalesOrderStatus.Draft, "DRAFT")]
    [Arguments(SalesOrderStatus.Cancelled, "CANCELLED: The customer called it off")]
    public async Task An_order_nobody_should_act_on_says_so_and_has_no_slip(SalesOrderStatus status, string mark)
    {
        await using var context = AppServices.NewContext();
        var printout = Printout(status);

        var printed = context.Render<SalesOrderSheet>(parameters => parameters.Add(p => p.Printout, printout));

        printed.Find(".print-mark").TextContent.Should().Be(mark);
        SalesOrderPrintouts.For(printout).Select(choice => choice.Label).Should().Equal("Sales Order");
    }

    [Test]
    public async Task The_slip_has_the_goods_and_the_signatures_and_no_price_anywhere()
    {
        await using var context = AppServices.NewContext();
        var choices = SalesOrderPrintouts.For(Printout(SalesOrderStatus.Confirmed));

        var printed = context.Render(choices[1].Document);

        choices.Select(choice => (choice.Label, choice.FileName)).Should().Equal(
            ("Sales Order", "Sales Order SO-2026-0001"), ("Delivery Slip", "Delivery Slip SO-2026-0001"));
        printed.Find("h1").TextContent.Should().Be("Delivery Slip: SO-2026-0001");
        printed.FindAll("thead th").Select(th => th.TextContent).Should().Equal("Code", "Product", "Quantity", "Unit", "Checked");
        printed.FindAll(".print-signatures p").Select(p => p.TextContent.Split(':')[0]).Should().Equal("Released by", "Received in good order by");
        var text = printed.Find(".print-document").TextContent;
        foreach (var price in new[] { "4.50", "4,860.00", "200.00", "500.00", "35.00", "50.00", "5,970.00", "5,410.00", "5,366.61", "10%", "SC/PWD" })
        {
            text.Should().NotContain(price, "the slip goes with the goods, past people the prices are not for");
        }
    }

    [Test]
    public void A_completed_order_the_customer_came_for_has_a_pickup_slip()
    {
        var order = Order(SalesOrderStatus.Completed);
        order.Fulfillment = Fulfillment.Pickup;

        SalesOrderPrintouts.For(new SalesOrderPrintout(order, PrintedAt)).Select(choice => choice.Label).Should().Equal("Sales Order", "Pickup Slip");
    }

    private static IEnumerable<string> Rows(IRenderedComponent<SalesOrderSheet> printed, string selector) =>
        printed.FindAll(selector).Select(row => string.Join('|', row.QuerySelectorAll("td").Select(td => td.TextContent)));

    private static SalesOrderPrintout Printout(SalesOrderStatus status) => new(Order(status), PrintedAt);

    private static SalesOrder Order(SalesOrderStatus status) => new()
    {
        Id = 1,
        Number = status == SalesOrderStatus.Draft ? null : "SO-2026-0001",
        Status = status,
        OrderDate = new DateOnly(2026, 12, 7),
        NeededOn = new DateOnly(2026, 12, 8),
        NeededAt = new TimeOnly(8, 0),
        Fulfillment = Fulfillment.Delivery,
        DeliveryAddress = "12 Rizal St., back door",
        CustomerName = "Kainan sa Kanto",
        CustomerAddress = "12 Rizal St.",
        CustomerTin = "123-456-789-000",
        CustomerReference = "PO 88",
        PaymentTermsDays = 30,
        ScPwdKind = ScPwdKind.SeniorCitizen,
        ScPwdName = "Nena Cruz",
        ScPwdIdNumber = "SC-12345",
        Notes = "Ring twice",
        CancelReason = status == SalesOrderStatus.Cancelled ? "The customer called it off" : null,
        Lines =
        [
            new() { SortOrder = 3, ProductCode = "PAS-001", ProductName = "Ensaymada", Unit = "pc", IsVatable = true, Quantity = 2m, UnitPrice = 35m, IsScPwd = true, Amount = 50m },
            new() { SortOrder = 1, ProductCode = "PAN-001", ProductName = "Pandesal", Unit = "pc", IsVatable = true, Quantity = 1200m, UnitPrice = 4.5m, DiscountPercent = 10m, Amount = 4860m },
            new() { SortOrder = 2, ProductCode = "DRK-001", ProductName = "Bottled Water", Unit = "case", Quantity = 2.5m, UnitPrice = 200m, Amount = 500m },
        ],
        Totals = new SalesOrderTotals
        {
            GrossAmount = 5970m, DiscountAmount = 540m, LessVatAmount = 7.5m, ScPwdDiscountAmount = 12.5m, TotalAmount = 5410m, VatableSales = 4339.29m,
            VatAmount = 520.71m, VatExemptSales = 550m, WithholdingTaxAmount = 43.39m, AmountDue = 5366.61m,
        },
    };
}
