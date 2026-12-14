using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.Domain.Entities;

/// <summary>
/// A sales order: a customer's products and quantities at their prices, with the discounts and taxes the order takes, and
/// when and how it's wanted. Numbered SO-YYYY-#### as it's first saved (<see cref="FormSeries"/>), in sequence with no gaps.
/// It keeps the customer's name, TIN and address, each line's product and price, and the rates it was worked out at
/// (VAT, the Senior Citizen or PWD discount, withholding), so an order reads the same whatever changes after it. Its totals
/// (<see cref="Totals"/>) are worked out by SalesOrderRules as it's saved, and stored, so reports read them as they were.
/// </summary>
public sealed class SalesOrder
{
    public const int NumberMaxLength = 20;
    public const int ShortTextMaxLength = 100;
    public const int TextMaxLength = 300;

    public int Id { get; set; }

    /// <summary>
    /// SO-2026-0001: null while a draft, taken as the order is confirmed and never again, so a deleted draft leaves no gap in
    /// the numbers.
    /// </summary>
    public string? Number { get; set; }

    public DateOnly OrderDate { get; set; }

    /// <summary>The day it's to be picked up or delivered.</summary>
    public DateOnly NeededOn { get; set; }

    /// <summary>The time it's wanted, if the customer said.</summary>
    public TimeOnly? NeededAt { get; set; }

    public Fulfillment Fulfillment { get; set; }

    /// <summary>Where a delivery goes: the customer's address to start with.</summary>
    public string? DeliveryAddress { get; set; }

    public int CustomerId { get; set; }

    public Customer? Customer { get; set; }

    /// <summary>The customer's name as it was when the order was saved.</summary>
    public string CustomerName { get; set; } = string.Empty;

    public string? CustomerTin { get; set; }

    public string? CustomerAddress { get; set; }

    /// <summary>The customer's own reference for the order: their purchase order's number.</summary>
    public string? CustomerReference { get; set; }

    public SalesOrderStatus Status { get; set; }

    /// <summary>How VAT applies to this order: the customer's treatment to start with.</summary>
    public VatTreatment VatTreatment { get; set; }

    /// <summary>The VAT rate the order is worked out at: Settings → Sales and Dates' to start with (12).</summary>
    public decimal VatPercent { get; set; }

    /// <summary>The Senior Citizen or PWD discount's rate: Settings → Sales and Dates' to start with (20).</summary>
    public decimal ScPwdDiscountPercent { get; set; }

    /// <summary>The expanded withholding tax withheld, as a percent of the sale net of VAT: the customer's to start with.</summary>
    public decimal WithholdingTaxPercent { get; set; }

    /// <summary>A discount on every line but those a Senior Citizen or PWD discount is on, as a percent, over each line's own.</summary>
    public decimal OrderDiscountPercent { get; set; }

    /// <summary>The card shown for the lines that take a Senior Citizen or PWD discount; null for none.</summary>
    public ScPwdKind? ScPwdKind { get; set; }

    /// <summary>The Senior Citizen's or PWD's name, as their card has it.</summary>
    public string? ScPwdName { get; set; }

    /// <summary>Their card's ID number.</summary>
    public string? ScPwdIdNumber { get; set; }

    /// <summary>Days to pay: the customer's terms to start with.</summary>
    public int PaymentTermsDays { get; set; }

    public string? Notes { get; set; }

    /// <summary>The order's totals as it was last saved.</summary>
    public SalesOrderTotals Totals { get; set; } = new();

    /// <summary>When it was first saved.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>When it was last saved: what the Sales Order API's changes since a moment go by.</summary>
    public DateTime ChangedAt { get; set; }

    public DateTime? ConfirmedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    public string? CancelReason { get; set; }

    /// <summary>PostgreSQL's xmin.</summary>
    public uint Version { get; set; }

    public List<SalesOrderLine> Lines { get; set; } = [];
}

/// <summary>
/// A sales order's line: a product as it was (its code, name, unit, VATability and TinapayanRMS link), how many, its price
/// for this customer, VAT included when VATable, and its discount: a percent of its own, or the Senior Citizen or PWD
/// discount (<see cref="IsScPwd"/>), never both, as the law gives the higher of the two and not the two together.
/// </summary>
public sealed class SalesOrderLine
{
    public int Id { get; set; }

    public int SalesOrderId { get; set; }

    /// <summary>From 1, in the order's order.</summary>
    public int SortOrder { get; set; }

    public int ProductId { get; set; }

    public string ProductCode { get; set; } = string.Empty;

    public string ProductName { get; set; } = string.Empty;

    public string Unit { get; set; } = string.Empty;

    public int? RmsProductId { get; set; }

    public bool IsVatable { get; set; }

    /// <summary>Above 0.</summary>
    public decimal Quantity { get; set; }

    /// <summary>A unit's price, VAT included when VATable: the customer's own, or the product's, or as typed.</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>The line's own discount, as a percent: 0 to 100.</summary>
    public decimal DiscountPercent { get; set; }

    /// <summary>For the Senior Citizen or PWD on the order: VAT-exempt, less the order's Senior Citizen or PWD discount.</summary>
    public bool IsScPwd { get; set; }

    /// <summary>What the line comes to, after its discounts, as it was last saved.</summary>
    public decimal Amount { get; set; }
}

/// <summary>
/// A sales order's totals, as an official receipt breaks them down, each to the centavo:
/// <see cref="GrossAmount"/> less <see cref="DiscountAmount"/>, less <see cref="LessVatAmount"/> (the VAT on lines that don't
/// pay it), less <see cref="ScPwdDiscountAmount"/>, is <see cref="TotalAmount"/>, which is also
/// <see cref="VatableSales"/> + <see cref="VatAmount"/> + <see cref="VatExemptSales"/> + <see cref="ZeroRatedSales"/>;
/// less <see cref="WithholdingTaxAmount"/>, it's <see cref="AmountDue"/>.
/// </summary>
public sealed record SalesOrderTotals
{
    /// <summary>Every line's quantity times its price.</summary>
    public decimal GrossAmount { get; init; }

    /// <summary>The lines' own and the order's discounts.</summary>
    public decimal DiscountAmount { get; init; }

    /// <summary>
    /// The VAT taken off the lines that don't pay it: a Senior Citizen's or PWD's, and every VATable line of a VAT-exempt or
    /// zero-rated buyer, whose prices include it.
    /// </summary>
    public decimal LessVatAmount { get; init; }

    /// <summary>The Senior Citizen or PWD discount, on their lines' price without VAT.</summary>
    public decimal ScPwdDiscountAmount { get; init; }

    /// <summary>The VATable lines' amount without their VAT.</summary>
    public decimal VatableSales { get; init; }

    public decimal VatAmount { get; init; }

    /// <summary>Lines of products that aren't VATable, the Senior Citizen's or PWD's lines, and every line of a VAT-exempt buyer.</summary>
    public decimal VatExemptSales { get; init; }

    /// <summary>A zero-rated buyer's VATable lines, without their VAT.</summary>
    public decimal ZeroRatedSales { get; init; }

    /// <summary>What the order comes to.</summary>
    public decimal TotalAmount { get; init; }

    /// <summary>The expanded withholding tax the customer withholds, on the sale net of VAT.</summary>
    public decimal WithholdingTaxAmount { get; init; }

    /// <summary>What the customer pays: the total less what they withhold.</summary>
    public decimal AmountDue { get; init; }
}
