using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.Domain.Entities;

/// <summary>
/// A customer: who a sales order is for, the prices they're given (<see cref="Prices"/>, over each product's own), how VAT
/// applies to them, the expanded withholding tax they withhold as a withholding agent, and the payment terms. A customer
/// with orders isn't deleted: it's made inactive. A sales order keeps the customer's name, TIN and address as they were.
/// </summary>
public sealed class Customer
{
    public const int CodeMaxLength = 20;
    public const int NameMaxLength = 150;
    public const int TinMaxLength = 20;
    public const int ShortTextMaxLength = 100;
    public const int TextMaxLength = 300;

    public int Id { get; set; }

    /// <summary>The business's own short code, unique ignoring case: "C-0001", "JOLLY-MKT".</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>The customer's name, or the business's registered name, unique ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    public CustomerKind Kind { get; set; }

    /// <summary>The Tax Identification Number, as written: "123-456-789-000".</summary>
    public string? Tin { get; set; }

    /// <summary>A business's business style, as an invoice names it.</summary>
    public string? BusinessStyle { get; set; }

    public string? Address { get; set; }

    public string? ContactPerson { get; set; }

    public string? Phone { get; set; }

    public string? Email { get; set; }

    public VatTreatment VatTreatment { get; set; }

    /// <summary>
    /// The expanded withholding tax the customer withholds from what it pays, as a percent of the sale net of VAT: 1 for goods
    /// purchased by a top withholding agent, 0 for a customer that withholds nothing. 0 to 15.
    /// </summary>
    public decimal WithholdingTaxPercent { get; set; }

    /// <summary>Days to pay after the order: 0 for cash on delivery.</summary>
    public int PaymentTermsDays { get; set; }

    /// <summary>How much the customer may owe at once; null for no limit.</summary>
    public decimal? CreditLimit { get; set; }

    /// <summary>A regular Senior Citizen or PWD customer's card, which a new order of theirs starts with; null for none.</summary>
    public ScPwdKind? ScPwdKind { get; set; }

    /// <summary>The Senior Citizen's or PWD's ID number, kept with their kind.</summary>
    public string? ScPwdIdNumber { get; set; }

    public bool IsActive { get; set; } = true;

    public string? Notes { get; set; }

    /// <summary>PostgreSQL's xmin: a save over a version saved since is refused.</summary>
    public uint Version { get; set; }

    /// <summary>The customer's own prices, a product's each, over the product's price.</summary>
    public List<CustomerPrice> Prices { get; set; } = [];
}

/// <summary>A product's price for one customer, VAT included as a product's price is: over the product's own on their orders.</summary>
public sealed class CustomerPrice
{
    public int Id { get; set; }

    public int CustomerId { get; set; }

    public int ProductId { get; set; }

    public decimal Price { get; set; }
}
