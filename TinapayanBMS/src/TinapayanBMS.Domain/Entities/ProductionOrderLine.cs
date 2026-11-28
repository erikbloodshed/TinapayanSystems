namespace TinapayanBMS.Domain.Entities;

/// <summary>A product on an order and how many of it, in the unit of its recipe's yield (pieces).</summary>
public sealed class ProductionOrderLine
{
    public int Id { get; set; }

    public int ProductionOrderId { get; set; }

    public int SortOrder { get; set; }

    /// <summary>The product's id in TinapayanRMS.</summary>
    public int ProductId { get; set; }

    /// <summary>Its name as entered.</summary>
    public string ProductName { get; set; } = string.Empty;

    public decimal Quantity { get; set; }
}
