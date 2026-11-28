namespace TinapayanBMS.Domain.Entities;

/// <summary>A product on a standing order and how many of it each day.</summary>
public sealed class StandingOrderLine
{
    public int Id { get; set; }

    public int StandingOrderId { get; set; }

    public int SortOrder { get; set; }

    public int ProductId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    public decimal Quantity { get; set; }
}
