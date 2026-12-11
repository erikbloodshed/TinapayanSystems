using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>A purchase order line's figures, as the totals count them: typed on the form or kept on the order.</summary>
public readonly record struct PricedLine(decimal Quantity, decimal UnitPrice, decimal Discount, bool IsDiscountPercent, bool IsTaxable)
{
    public static PricedLine Of(PurchaseOrderLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new(line.Quantity, line.UnitPrice, line.Discount, line.IsDiscountPercent, line.IsTaxable);
    }
}

/// <summary>An order's figures: Subtotal less Discount, plus VAT, is the Total.</summary>
public sealed record OrderTotals(decimal Subtotal, decimal Discount, decimal Tax, decimal Total);

/// <summary>
/// A purchase order's money (docs/adr/0027), TinapayanHub's OrderRules without the freight: prices are without VAT; a
/// line's discount is a percentage of its price or an amount off each unit; VAT is the order's rate on the taxed lines'
/// amounts after discount, rounded once. Every figure is to the centavo, half away from zero.
/// </summary>
public static class PurchaseOrderTotals
{
    public const int MoneyDecimals = 2;

    /// <summary>A figure to the centavo, half away from zero.</summary>
    public static decimal Money(decimal value) => Math.Round(value, MoneyDecimals, MidpointRounding.AwayFromZero);

    /// <summary>The line before discount: its quantity times its price.</summary>
    public static decimal Gross(PricedLine line) => Money(line.Quantity * line.UnitPrice);

    /// <summary>The line's amount: its quantity times its price, less its discount; never below 0.</summary>
    public static decimal Net(PricedLine line) => Money(Math.Max(0m, line.IsDiscountPercent
        ? line.Quantity * line.UnitPrice * (1m - (line.Discount / 100m))
        : line.Quantity * (line.UnitPrice - line.Discount)));

    /// <summary>The price of one of the line's unit after discount, to 4 decimals, as the approval keeps it; never below 0.</summary>
    public static decimal NetUnitPrice(decimal unitPrice, decimal discount, bool isDiscountPercent) => Math.Round(
        Math.Max(0m, isDiscountPercent ? unitPrice * (1m - (discount / 100m)) : unitPrice - discount), UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);

    /// <inheritdoc cref="NetUnitPrice(decimal, decimal, bool)"/>
    public static decimal NetUnitPrice(PurchaseOrderLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return NetUnitPrice(line.UnitPrice, line.Discount, line.IsDiscountPercent);
    }

    /// <summary>The order's figures at <paramref name="taxRate"/> percent.</summary>
    public static OrderTotals Of(IEnumerable<PricedLine> lines, decimal taxRate)
    {
        ArgumentNullException.ThrowIfNull(lines);
        decimal subtotal = 0m, net = 0m, taxed = 0m;
        foreach (var line in lines)
        {
            var amount = Net(line);
            subtotal += Gross(line);
            net += amount;
            taxed += line.IsTaxable ? amount : 0m;
        }

        var tax = Money(taxed * taxRate / 100m);
        return new(subtotal, subtotal - net, tax, net + tax);
    }

    /// <summary>A kept order's figures, at its own rate.</summary>
    public static OrderTotals Of(PurchaseOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return Of(order.Lines.Select(PricedLine.Of), order.TaxRate);
    }
}
