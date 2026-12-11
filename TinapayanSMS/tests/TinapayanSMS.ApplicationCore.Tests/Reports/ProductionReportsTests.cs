using AwesomeAssertions;
using TinapayanSMS.ApplicationCore.Reports;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Tests.Reports;

/// <summary>
/// The Production report: the orders to make (confirmed, or completed) added up product by product for the day they're
/// needed on, with the orders behind each, what's been made so far against the total, and the products bought in apart.
/// </summary>
public class ProductionReportsTests
{
    private static readonly DateOnly Tuesday = new(2026, 12, 8);
    private static readonly DateOnly Wednesday = new(2026, 12, 9);

    private const int Pandesal = 1;
    private const int Ensaymada = 2;
    private const int Juice = 3;

    [Test]
    public void A_days_orders_are_added_up_by_product_with_the_orders_behind_each()
    {
        SalesOrder[] orders =
        [
            Order(1, "SO-2026-0001", "Kainan sa Kanto", Wednesday, new TimeOnly(6, 0), PandesalLine(300m), EnsaymadaLine(12m)),
            Order(2, "SO-2026-0002", "Nena Cruz", Wednesday, null, PandesalLine(200m)),
            Order(3, "SO-2026-0003", "Lito's Carinderia", Wednesday, new TimeOnly(5, 30), PandesalLine(50m), PandesalLine(25m)),
            Order(4, "SO-2026-0004", "Kainan sa Kanto", Tuesday, null, PandesalLine(10m)),
        ];

        var report = ProductionReports.Of(orders, [], Wednesday, Wednesday);

        var day = report.Days.Should().ContainSingle().Subject;
        day.Day.Should().Be(Wednesday);
        day.Made.Select(p => (p.Code, p.Ordered, p.Produced, p.StillToMake)).Should().Equal(("ENS-001", 12m, 0m, 12m), ("PAN-001", 575m, 0m, 575m));
        day.Made[1].Orders.Select(o => (o.OrderNumber, o.Quantity)).Should().Equal(
            [("SO-2026-0003", 75m), ("SO-2026-0001", 300m), ("SO-2026-0002", 200m)],
            "by the time each is needed, any time last; Lito's two lines of Pandesal are one");
    }

    [Test]
    public void Only_confirmed_and_handed_over_orders_are_made_for()
    {
        SalesOrder[] orders =
        [
            Order(1, "SO-2026-0001", "Kainan sa Kanto", Wednesday, null, PandesalLine(100m)),
            In(SalesOrderStatus.Completed, Order(2, "SO-2026-0002", "Kainan sa Kanto", Wednesday, null, PandesalLine(20m))),
            In(SalesOrderStatus.Draft, Order(3, string.Empty, "Kainan sa Kanto", Wednesday, null, PandesalLine(7m))),
            In(SalesOrderStatus.Cancelled, Order(4, "SO-2026-0003", "Kainan sa Kanto", Wednesday, null, PandesalLine(9m))),
        ];

        var product = ProductionReports.Of(orders, [], Wednesday, Wednesday).Days.Single().Made.Single();

        product.Ordered.Should().Be(120m);
        product.Orders.Select(o => (o.OrderNumber, o.IsHandedOver)).Should().Equal(("SO-2026-0001", false), ("SO-2026-0002", true));
    }

    [Test]
    public void Whats_made_is_set_against_the_total_and_any_over_it_is_extra()
    {
        SalesOrder[] orders = [Order(1, "SO-2026-0001", "Kainan sa Kanto", Wednesday, null, PandesalLine(500m), EnsaymadaLine(12m))];
        ProductionCount[] counts = [Count(Wednesday, Pandesal, 300m, version: 7), Count(Wednesday, Ensaymada, 15m, version: 8)];

        var made = ProductionReports.Of(orders, counts, Wednesday, Wednesday).Days.Single().Made;

        made.Select(p => (p.Product, p.Produced, p.StillToMake, p.Extra, p.Version)).Should().Equal(
            ("Ensaymada", 15m, 0m, 3m, (uint?)8),
            ("Pandesal", 300m, 200m, 0m, (uint?)7));
    }

    [Test]
    public void Whats_made_for_orders_since_cancelled_still_shows_all_of_it_extra()
    {
        var count = Count(Wednesday, Pandesal, 40m, version: 3);
        count.Product = new Product { Id = Pandesal, Code = "PAN-001", Name = "Pandesal" };

        var report = ProductionReports.Of([], [count, Count(Wednesday, Ensaymada, 0m, version: 4)], Wednesday, Wednesday);

        report.Days.Should().ContainSingle().Which.Made.Select(p => (p.Code, p.Ordered, p.Extra)).Should().Equal(("PAN-001", 0m, 40m));
    }

    [Test]
    public void A_product_bought_in_is_shown_apart_with_nothing_to_count()
    {
        var juice = new SalesOrderLine { ProductId = Juice, ProductCode = "DRK-001", ProductName = "Calamansi Juice", Unit = "bottle", Quantity = 24m };
        SalesOrder[] orders = [Order(1, "SO-2026-0001", "Kainan sa Kanto", Wednesday, null, PandesalLine(100m), juice)];

        var day = ProductionReports.Of(orders, [Count(Wednesday, Juice, 5m, version: 9, unit: "bottle")], Wednesday, Wednesday).Days.Single();

        day.Made.Select(p => p.Product).Should().Equal("Pandesal");
        day.NotMade.Select(p => (p.Product, p.Ordered, p.Produced, p.Version)).Should().Equal(("Calamansi Juice", 24m, 0m, (uint?)null));
    }

    [Test]
    public void A_product_ordered_in_two_units_is_added_up_in_each()
    {
        var dozen = PandesalLine(3m);
        dozen.Unit = "dozen";
        SalesOrder[] orders = [Order(1, "SO-2026-0001", "Kainan sa Kanto", Wednesday, null, PandesalLine(100m), dozen)];

        var made = ProductionReports.Of(orders, [], Wednesday, Wednesday).Days.Single().Made;

        made.Select(p => (p.Unit, p.Ordered)).Should().Equal(("dozen", 3m), ("pc", 100m));
    }

    [Test]
    public void Each_day_needed_has_its_own_totals()
    {
        SalesOrder[] orders =
        [
            Order(1, "SO-2026-0001", "Kainan sa Kanto", Tuesday, null, PandesalLine(100m)),
            Order(2, "SO-2026-0002", "Kainan sa Kanto", Wednesday, null, PandesalLine(250m)),
        ];

        var report = ProductionReports.Of(orders, [], Tuesday, Wednesday);

        report.Days.Select(d => (d.Day, d.Made.Single().Ordered)).Should().Equal((Tuesday, 100m), (Wednesday, 250m));
    }

    [Test]
    public void Whats_made_is_from_none_up()
    {
        ProductionReports.EnsureProduced(0m);
        ProductionReports.EnsureProduced(1_250.5m);

        FluentActions.Invoking(() => ProductionReports.EnsureProduced(-1m)).Should().Throw<BusinessRuleException>().WithMessage("What's made must be from 0 to *");
        FluentActions.Invoking(() => ProductionReports.EnsureProduced(ProductionReports.MaxProduced + 1m)).Should().Throw<BusinessRuleException>();
    }

    private static SalesOrder Order(int id, string number, string customer, DateOnly neededOn, TimeOnly? neededAt, params SalesOrderLine[] lines) => new()
    {
        Id = id, Number = number.Length == 0 ? null : number, CustomerName = customer, Status = SalesOrderStatus.Confirmed,
        OrderDate = Tuesday, NeededOn = neededOn, NeededAt = neededAt, Lines = [.. lines],
    };

    private static SalesOrder In(SalesOrderStatus status, SalesOrder order)
    {
        order.Status = status;
        return order;
    }

    private static SalesOrderLine PandesalLine(decimal quantity) => new()
    {
        ProductId = Pandesal, ProductCode = "PAN-001", ProductName = "Pandesal", Unit = "pc", RmsProductId = 1, Quantity = quantity,
    };

    private static SalesOrderLine EnsaymadaLine(decimal quantity) => new()
    {
        ProductId = Ensaymada, ProductCode = "ENS-001", ProductName = "Ensaymada", Unit = "pc", RmsProductId = 2, Quantity = quantity,
    };

    private static ProductionCount Count(DateOnly day, int productId, decimal produced, uint version, string unit = "pc") => new()
    {
        Day = day, ProductId = productId, Unit = unit, Produced = produced, Version = version,
    };
}

