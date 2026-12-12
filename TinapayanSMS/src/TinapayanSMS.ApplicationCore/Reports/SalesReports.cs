using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Reports;

/// <summary>
/// A day's sales, as the orders' totals break them down: <see cref="Gross"/> less <see cref="Discounts"/>, less
/// <see cref="LessVat"/> (the VAT a Senior Citizen's or PWD's lines, and a VAT-exempt or zero-rated buyer's, don't pay),
/// less <see cref="ScPwdDiscount"/>, is <see cref="Total"/>.
/// </summary>
public sealed record DailySalesRow(
    DateOnly Day,
    int Orders,
    decimal Gross,
    decimal Discounts,
    decimal LessVat,
    decimal ScPwdDiscount,
    decimal VatableSales,
    decimal Vat,
    decimal VatExemptSales,
    decimal ZeroRatedSales,
    decimal Total,
    decimal WithholdingTax,
    decimal AmountDue);

/// <summary>A customer's sales over the period.</summary>
public sealed record CustomerSalesRow(int CustomerId, string Customer, int Orders, decimal Total, decimal WithholdingTax, decimal AmountDue);

/// <summary>
/// A product's sales over the period: how many, and what they came to: <see cref="Gross"/> less <see cref="Discounts"/>
/// (its lines' and orders' discounts, and the Senior Citizen or PWD discount), less <see cref="LessVat"/>, is
/// <see cref="Amount"/>.
/// </summary>
public sealed record ProductSalesRow(
    int ProductId,
    string Code,
    string Product,
    string Unit,
    decimal Quantity,
    decimal Gross,
    decimal Discounts,
    decimal LessVat,
    decimal Amount);

/// <summary>
/// A line of the Senior Citizen and PWD sales book (as Revenue Regulations 7-2010 and 5-2017 ask it be kept): the order, the
/// buyer and their card, and what their lines came to.
/// </summary>
public sealed record ScPwdSalesRow(
    DateOnly Day,
    string OrderNumber,
    string Kind,
    string Name,
    string IdNumber,
    decimal Gross,
    decimal LessVat,
    decimal Discount,
    decimal Net);

/// <summary>The Reports screen's tables over a period: the sales confirmed or completed, by their order's date.</summary>
public sealed record SalesReport(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<DailySalesRow> Days,
    IReadOnlyList<CustomerSalesRow> Customers,
    IReadOnlyList<ProductSalesRow> Products,
    IReadOnlyList<ScPwdSalesRow> ScPwdSales)
{
    /// <summary>The period's totals, as a row of the daily table.</summary>
    public DailySalesRow Total => new(
        To,
        Days.Sum(d => d.Orders),
        Days.Sum(d => d.Gross),
        Days.Sum(d => d.Discounts),
        Days.Sum(d => d.LessVat),
        Days.Sum(d => d.ScPwdDiscount),
        Days.Sum(d => d.VatableSales),
        Days.Sum(d => d.Vat),
        Days.Sum(d => d.VatExemptSales),
        Days.Sum(d => d.ZeroRatedSales),
        Days.Sum(d => d.Total),
        Days.Sum(d => d.WithholdingTax),
        Days.Sum(d => d.AmountDue));
}

/// <summary>
/// Works the Reports screen's tables out of the orders saved: their stored totals for the days and customers, as they were
/// saved, and each line's figures (SalesOrderRules) for the products and the Senior Citizen and PWD sales book. Drafts and
/// cancelled orders aren't sales.
/// </summary>
public static class SalesReports
{
    /// <summary>The longest period one report covers: a year and a day.</summary>
    public const int MaxDays = 366;

    public static void EnsurePeriod(DateOnly from, DateOnly to)
    {
        if (to < from)
        {
            throw new BusinessRuleException("The period ends before it starts: make To the same day as From or later.");
        }

        if (to.DayNumber - from.DayNumber + 1 > MaxDays)
        {
            throw new BusinessRuleException($"A report covers at most {MaxDays} days. Make the period shorter.");
        }
    }

    public static SalesReport Of(IReadOnlyList<SalesOrder> orders, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(orders);
        var sales = orders
            .Where(o => SalesOrderStatusRules.IsSale(o.Status) && o.OrderDate >= from && o.OrderDate <= to)
            .OrderBy(o => o.OrderDate).ThenBy(o => o.Number, StringComparer.Ordinal)
            .ToList();
        return new SalesReport(from, to, DaysOf(sales), CustomersOf(sales), ProductsOf(sales), ScPwdOf(sales));
    }

    private static List<DailySalesRow> DaysOf(List<SalesOrder> sales) =>
    [
        .. sales.GroupBy(o => o.OrderDate).Select(day => new DailySalesRow(
            day.Key,
            day.Count(),
            day.Sum(o => o.Totals.GrossAmount),
            day.Sum(o => o.Totals.DiscountAmount),
            day.Sum(o => o.Totals.LessVatAmount),
            day.Sum(o => o.Totals.ScPwdDiscountAmount),
            day.Sum(o => o.Totals.VatableSales),
            day.Sum(o => o.Totals.VatAmount),
            day.Sum(o => o.Totals.VatExemptSales),
            day.Sum(o => o.Totals.ZeroRatedSales),
            day.Sum(o => o.Totals.TotalAmount),
            day.Sum(o => o.Totals.WithholdingTaxAmount),
            day.Sum(o => o.Totals.AmountDue))),
    ];

    private static List<CustomerSalesRow> CustomersOf(List<SalesOrder> sales) =>
    [
        .. sales.GroupBy(o => o.CustomerId)
            .Select(c => new CustomerSalesRow(
                c.Key,
                c.Last().CustomerName,
                c.Count(),
                c.Sum(o => o.Totals.TotalAmount),
                c.Sum(o => o.Totals.WithholdingTaxAmount),
                c.Sum(o => o.Totals.AmountDue)))
            .OrderByDescending(c => c.Total).ThenBy(c => c.Customer, StringComparer.CurrentCultureIgnoreCase),
    ];

    private static List<ProductSalesRow> ProductsOf(List<SalesOrder> sales) =>
    [
        .. sales.SelectMany(o => o.Lines.Select(l => (Line: l, Figures: SalesOrderRules.FiguresOf(l, o))))
            .GroupBy(l => l.Line.ProductId)
            .Select(p =>
            {
                var last = p.Last().Line;
                return new ProductSalesRow(
                    p.Key,
                    last.ProductCode,
                    last.ProductName,
                    last.Unit,
                    p.Sum(l => l.Line.Quantity),
                    p.Sum(l => l.Figures.Gross),
                    p.Sum(l => l.Figures.Discount + l.Figures.ScPwdDiscount),
                    p.Sum(l => l.Figures.LessVat),
                    p.Sum(l => l.Figures.Amount));
            })
            .OrderByDescending(p => p.Amount).ThenBy(p => p.Product, StringComparer.CurrentCultureIgnoreCase),
    ];

    private static List<ScPwdSalesRow> ScPwdOf(List<SalesOrder> sales) =>
    [
        .. sales.Where(o => o.Lines.Any(l => l.IsScPwd)).Select(o =>
        {
            var figures = o.Lines.Where(l => l.IsScPwd).Select(l => SalesOrderRules.FiguresOf(l, o)).ToList();
            return new ScPwdSalesRow(
                o.OrderDate,
                o.Number ?? string.Empty,
                o.ScPwdKind == ScPwdKind.Pwd ? "PWD" : "Senior Citizen",
                o.ScPwdName ?? string.Empty,
                o.ScPwdIdNumber ?? string.Empty,
                figures.Sum(f => f.Gross),
                figures.Sum(f => f.LessVat),
                figures.Sum(f => f.ScPwdDiscount),
                figures.Sum(f => f.Amount));
        }),
    ];
}
