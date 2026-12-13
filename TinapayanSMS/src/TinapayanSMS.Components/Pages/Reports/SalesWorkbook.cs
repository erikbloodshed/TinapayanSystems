using Tinapayan.Shared.Components.Controls;
using TinapayanSMS.ApplicationCore.Reports;
using TinapayanSMS.Presentation.Shared;

namespace TinapayanSMS.Components.Pages.Reports;

/// <summary>The Reports screen's four tables as a workbook, a sheet each, with the period's totals under the days.</summary>
public static class SalesWorkbook
{
    public static byte[] Of(SalesReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        const string money = ExcelWorkbook.Money;
        IReadOnlyList<(DailySalesRow Row, bool IsTotal)> days = [.. report.Days.Select(d => (d, false)), (report.Total, true)];
        return ExcelWorkbook.Build(
            DateText.ExcelFormat,
            ExcelSheet.Of(
                "By Day",
                days,
                new ExcelColumn<(DailySalesRow Row, bool IsTotal)>("Day", d => d.IsTotal ? new ExcelCell("Total", Bold: true) : d.Row.Day.ToDateTime(TimeOnly.MinValue)),
                new("Orders", d => d.Row.Orders, ExcelWorkbook.Whole),
                new("Gross", d => d.Row.Gross, money),
                new("Discounts", d => d.Row.Discounts, money),
                new("Less VAT", d => d.Row.LessVat, money),
                new("SC/PWD Discount", d => d.Row.ScPwdDiscount, money),
                new("VATable Sales", d => d.Row.VatableSales, money),
                new("VAT", d => d.Row.Vat, money),
                new("VAT-Exempt Sales", d => d.Row.VatExemptSales, money),
                new("Zero-Rated Sales", d => d.Row.ZeroRatedSales, money),
                new("Total", d => d.Row.Total, money),
                new("Withholding Tax", d => d.Row.WithholdingTax, money),
                new("Amount Due", d => d.Row.AmountDue, money)),
            ExcelSheet.Of(
                "By Customer",
                report.Customers,
                new ExcelColumn<CustomerSalesRow>("Customer", c => c.Customer),
                new("Orders", c => c.Orders, ExcelWorkbook.Whole),
                new("Total", c => c.Total, money),
                new("Withholding Tax", c => c.WithholdingTax, money),
                new("Amount Due", c => c.AmountDue, money)),
            ExcelSheet.Of(
                "By Product",
                report.Products,
                new ExcelColumn<ProductSalesRow>("Code", p => p.Code),
                new("Product", p => p.Product),
                new("Quantity", p => ExcelWorkbook.Quantity(p.Quantity)),
                new("Unit", p => p.Unit),
                new("Gross", p => p.Gross, money),
                new("Discounts", p => p.Discounts, money),
                new("Less VAT", p => p.LessVat, money),
                new("Amount", p => p.Amount, money)),
            ExcelSheet.Of(
                "Senior Citizen & PWD",
                report.ScPwdSales,
                new ExcelColumn<ScPwdSalesRow>("Day", s => s.Day.ToDateTime(TimeOnly.MinValue)),
                new("Order", s => s.OrderNumber),
                new("Card", s => s.Kind),
                new("Name", s => s.Name),
                new("ID Number", s => s.IdNumber),
                new("Gross", s => s.Gross, money),
                new("Less VAT", s => s.LessVat, money),
                new("Discount", s => s.Discount, money),
                new("Net", s => s.Net, money)));
    }
}
