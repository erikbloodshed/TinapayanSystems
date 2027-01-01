namespace TinapayanSMS.Domain.Entities;

/// <summary>
/// A product the business sells: its code, name, category and unit, and its price, VAT included when it's VATable. It may be
/// linked to a TinapayanRMS product (<see cref="RmsProductId"/>), which is what TinapayanBMS plans production by: an order's
/// line of a linked product reaches TinapayanBMS's Order Register; one of a product with no link is sold from stock. A
/// product on an order isn't deleted: it's made inactive.
/// </summary>
public sealed class Product
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 150;
    public const int CategoryMaxLength = 60;
    public const int UnitMaxLength = 20;
    public const int NotesMaxLength = 300;

    public int Id { get; set; }

    /// <summary>The business's code for it (a SKU or barcode), unique ignoring case.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Unique ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The folder the Products list files it in: "Breads", "Cakes"; none for Uncategorized.</summary>
    public string? Category { get; set; }

    /// <summary>What a quantity of one counts: "pc", "box", "tray".</summary>
    public string Unit { get; set; } = "pc";

    /// <summary>The price of one unit to any customer without a price of their own: VAT included when VATable.</summary>
    public decimal Price { get; set; }

    /// <summary>Sold with VAT; a product that isn't is VAT-exempt sales whoever purchases it.</summary>
    public bool IsVatable { get; set; } = true;

    public bool IsActive { get; set; } = true;

    /// <summary>The TinapayanRMS product it is, for TinapayanBMS to plan by; null for one sold from stock.</summary>
    public int? RmsProductId { get; set; }

    public string? Notes { get; set; }

    /// <summary>PostgreSQL's xmin.</summary>
    public uint Version { get; set; }
}
