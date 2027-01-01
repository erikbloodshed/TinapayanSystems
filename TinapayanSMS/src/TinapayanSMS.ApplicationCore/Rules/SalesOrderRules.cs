using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Rules;

/// <summary>
/// What one line of a sales order comes to, each figure to the centavo: its <see cref="Gross"/> (quantity times price), less
/// its <see cref="Discount"/>, less the VAT it doesn't pay (<see cref="LessVat"/>), less a Senior Citizen's or PWD's discount
/// (<see cref="ScPwdDiscount"/>), is its <see cref="Amount"/>; which is, split by how VAT applies to it,
/// <see cref="Vatable"/> + <see cref="Vat"/> + <see cref="Exempt"/> + <see cref="ZeroRated"/>.
/// </summary>
public sealed record LineFigures(
    decimal Gross,
    decimal Discount,
    decimal LessVat,
    decimal ScPwdDiscount,
    decimal Amount,
    decimal Vatable,
    decimal Vat,
    decimal Exempt,
    decimal ZeroRated)
{
    /// <summary>The line's amount net of VAT: what the expanded withholding tax is taken on.</summary>
    public decimal NetOfVat => Amount - Vat;
}

/// <summary>
/// A sales order's figures, Philippine rules: prices include VAT when the product is VATable (12% by default).
/// <list type="bullet">
/// <item>A line's own discount and the order's discount are taken off its price with VAT, one after the other (10% then 5%
/// is 14.5%), and the VAT is what's left's share: the amount over 1.12, the rest VAT.</item>
/// <item>A Senior Citizen's or PWD's line (RA 9994, RA 10754) is VAT-exempt: its price without VAT, less their discount (20%
/// by default) on that. It takes no other discount: the law gives the higher of the two, not both.</item>
/// <item>A VAT-exempt buyer's VATable lines are the price without VAT, as VAT-exempt sales; a zero-rated buyer's the same,
/// as zero-rated sales. A product that isn't VATable is VAT-exempt sales to anyone.</item>
/// <item>The expanded withholding tax a withholding agent withholds (1% for goods) is taken on the sale net of VAT, its
/// Senior Citizen's or PWD's lines aside, and comes off what they pay, not off the sale.</item>
/// </list>
/// Each line's figures are rounded to the centavo, half away from zero, and the order's are their sums, so the lines add up
/// to the totals exactly.
/// </summary>
public static class SalesOrderRules
{
    /// <summary>Money's places: centavos.</summary>
    public const int MoneyDecimals = 2;

    /// <summary>The most expanded withholding tax a customer withholds, as a percent: the highest EWT rate is 15.</summary>
    public const decimal MaxWithholdingTaxPercent = 15m;

    /// <summary>The most a quantity can be on one line.</summary>
    public const decimal MaxQuantity = 1_000_000m;

    /// <summary>The most a unit's price can be.</summary>
    public const decimal MaxUnitPrice = 10_000_000m;

    /// <summary><paramref name="value"/> to the centavo, half away from zero, as a receipt rounds it.</summary>
    public static decimal Money(decimal value) => Math.Round(value, MoneyDecimals, MidpointRounding.AwayFromZero);

    /// <summary>The discount two percents taken one after the other make, as a fraction: 10% then 5% is 0.145.</summary>
    public static decimal CombinedDiscount(decimal linePercent, decimal orderPercent) =>
        1m - ((1m - (linePercent / 100m)) * (1m - (orderPercent / 100m)));

    /// <summary>What <paramref name="line"/> comes to on <paramref name="order"/>, at its rates and for its buyer.</summary>
    public static LineFigures FiguresOf(SalesOrderLine line, SalesOrder order)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(order);
        var gross = Money(line.Quantity * line.UnitPrice);
        var withVat = 1m + (order.VatPercent / 100m);

        if (line.IsScPwd)
        {
            var withoutVat = line.IsVatable ? Money(gross / withVat) : gross;
            var scPwdDiscount = Money(withoutVat * order.ScPwdDiscountPercent / 100m);
            var amount = withoutVat - scPwdDiscount;
            return new LineFigures(gross, 0m, gross - withoutVat, scPwdDiscount, amount, 0m, 0m, amount, 0m);
        }

        var discount = Money(gross * CombinedDiscount(line.DiscountPercent, order.OrderDiscountPercent));
        var net = gross - discount;
        if (!line.IsVatable)
        {
            return new LineFigures(gross, discount, 0m, 0m, net, 0m, 0m, net, 0m);
        }

        var vatable = Money(net / withVat);
        return order.VatTreatment switch
        {
            VatTreatment.Exempt => new LineFigures(gross, discount, net - vatable, 0m, vatable, 0m, 0m, vatable, 0m),
            VatTreatment.ZeroRated => new LineFigures(gross, discount, net - vatable, 0m, vatable, 0m, 0m, 0m, vatable),
            _ => new LineFigures(gross, discount, 0m, 0m, net, vatable, net - vatable, 0m, 0m),
        };
    }

    /// <summary>
    /// <paramref name="order"/>'s totals from its lines' figures, and its withholding on the sale net of VAT, the Senior
    /// Citizen's or PWD's lines aside.
    /// </summary>
    public static SalesOrderTotals TotalsOf(SalesOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var lines = order.Lines.Select(line => (Line: line, Figures: FiguresOf(line, order))).ToList();
        var total = lines.Sum(l => l.Figures.Amount);
        var withholdingBase = lines.Where(l => !l.Line.IsScPwd).Sum(l => l.Figures.NetOfVat);
        var withholding = Money(withholdingBase * order.WithholdingTaxPercent / 100m);
        return new SalesOrderTotals
        {
            GrossAmount = lines.Sum(l => l.Figures.Gross),
            DiscountAmount = lines.Sum(l => l.Figures.Discount),
            LessVatAmount = lines.Sum(l => l.Figures.LessVat),
            ScPwdDiscountAmount = lines.Sum(l => l.Figures.ScPwdDiscount),
            VatableSales = lines.Sum(l => l.Figures.Vatable),
            VatAmount = lines.Sum(l => l.Figures.Vat),
            VatExemptSales = lines.Sum(l => l.Figures.Exempt),
            ZeroRatedSales = lines.Sum(l => l.Figures.ZeroRated),
            TotalAmount = total,
            WithholdingTaxAmount = withholding,
            AmountDue = total - withholding,
        };
    }

    /// <summary>
    /// Works <paramref name="order"/>'s figures out and writes them into it: each line's amount and the order's totals, as a
    /// save stores them.
    /// </summary>
    public static void WorkOut(SalesOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        foreach (var line in order.Lines)
        {
            line.Amount = FiguresOf(line, order).Amount;
        }

        order.Totals = TotalsOf(order);
    }

    /// <summary>Refuses an order that can't be saved as it is, saying what to put right.</summary>
    public static void EnsureValid(SalesOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.CustomerId <= 0)
        {
            throw new BusinessRuleException("Select the customer the order is for.");
        }

        if (order.NeededOn < order.OrderDate)
        {
            throw new BusinessRuleException("The order is needed before it was taken: make Needed On the order's date or later.");
        }

        if (order.Fulfillment == Fulfillment.Delivery && string.IsNullOrWhiteSpace(order.DeliveryAddress))
        {
            throw new BusinessRuleException("A delivery needs the address it goes to.");
        }

        EnsureRates(order);
        EnsureLength(order.DeliveryAddress, SalesOrder.TextMaxLength, "The delivery address");
        EnsureLength(order.CustomerReference, SalesOrder.ShortTextMaxLength, "The customer's reference");
        EnsureLength(order.ScPwdName, SalesOrder.ShortTextMaxLength, "The Senior Citizen's or PWD's name");
        EnsureLength(order.ScPwdIdNumber, SalesOrder.ShortTextMaxLength, "The ID number");
        EnsureLength(order.Notes, SalesOrder.TextMaxLength, "The notes");
        EnsureLength(order.CancelReason, SalesOrder.TextMaxLength, "The reason");

        foreach (var line in order.Lines)
        {
            EnsureLine(line);
        }

        if (order.Lines.Any(l => l.IsScPwd))
        {
            if (order.ScPwdKind is null || string.IsNullOrWhiteSpace(order.ScPwdName) || string.IsNullOrWhiteSpace(order.ScPwdIdNumber))
            {
                throw new BusinessRuleException(
                    "A Senior Citizen or PWD discount needs their card: select Senior Citizen or PWD, and type their name and ID number as the card has them.");
            }
        }

        if (order.Status != SalesOrderStatus.Draft && order.Lines.Count == 0)
        {
            throw new BusinessRuleException("An order with no products cannot be confirmed. Add what the customer ordered.");
        }

        if (order.Status == SalesOrderStatus.Cancelled && string.IsNullOrWhiteSpace(order.CancelReason))
        {
            throw new BusinessRuleException("Specify why the order is cancelled.");
        }
    }

    private static void EnsureRates(SalesOrder order)
    {
        if (order.VatPercent is < 0m or > 100m)
        {
            throw new BusinessRuleException("The VAT rate must be from 0 to 100%.");
        }

        if (order.ScPwdDiscountPercent is < 0m or > 100m)
        {
            throw new BusinessRuleException("The Senior Citizen or PWD discount must be from 0 to 100%.");
        }

        if (order.WithholdingTaxPercent < 0m || order.WithholdingTaxPercent > MaxWithholdingTaxPercent)
        {
            throw new BusinessRuleException($"The withholding tax must be from 0 to {MaxWithholdingTaxPercent:0}%.");
        }

        if (order.OrderDiscountPercent is < 0m or > 100m)
        {
            throw new BusinessRuleException("The order's discount must be from 0 to 100%.");
        }

        if (order.PaymentTermsDays is < 0 or > CustomerRules.MaxPaymentTermsDays)
        {
            throw new BusinessRuleException($"The payment terms must be from 0 to {CustomerRules.MaxPaymentTermsDays} days.");
        }
    }

    private static void EnsureLine(SalesOrderLine line)
    {
        if (line.Quantity <= 0m || line.Quantity > MaxQuantity)
        {
            throw new BusinessRuleException($"{line.ProductName}'s quantity must be above 0 and at most {MaxQuantity:#,0}.");
        }

        if (line.UnitPrice < 0m || line.UnitPrice > MaxUnitPrice)
        {
            throw new BusinessRuleException($"{line.ProductName}'s price must be from 0 to {MaxUnitPrice:#,0}.");
        }

        if (line.DiscountPercent is < 0m or > 100m)
        {
            throw new BusinessRuleException($"{line.ProductName}'s discount must be from 0 to 100%.");
        }

        if (line.IsScPwd && line.DiscountPercent != 0m)
        {
            throw new BusinessRuleException(
                $"{line.ProductName} has the Senior Citizen or PWD discount and a discount of its own. The law gives the higher of the two, not both: remove one.");
        }
    }

    private static void EnsureLength(string? text, int max, string what)
    {
        if (text is not null && text.Trim().Length > max)
        {
            throw new BusinessRuleException($"{what} can be at most {max} characters.");
        }
    }
}
