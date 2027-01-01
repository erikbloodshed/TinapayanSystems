namespace TinapayanSMS.Domain.Entities;

/// <summary>
/// How much of a product has been made for a day's orders so far, typed on the Reports screen's Production report against
/// the orders' total, so a product made in part shows what's still to make. One for each day, product and unit at most;
/// the day is the orders' Needed On. The count is the whole made so far, typed over as more comes out.
/// </summary>
public sealed class ProductionCount
{
    public int Id { get; set; }

    /// <summary>The day the orders are needed on.</summary>
    public DateOnly Day { get; set; }

    public int ProductId { get; set; }

    /// <summary>The product, read with the counts for one whose orders are gone (Reports → Production).</summary>
    public Product? Product { get; set; }

    /// <summary>The unit the orders' lines are in, as they saved it: a product whose unit changed is counted in each.</summary>
    public string Unit { get; set; } = string.Empty;

    /// <summary>How many have been made, in <see cref="Unit"/>: 0 and up, more than ordered being extra.</summary>
    public decimal Produced { get; set; }

    /// <summary>When it was last typed, the business's local time.</summary>
    public DateTime ChangedAt { get; set; }

    /// <summary>PostgreSQL's xmin: a count typed over one changed on another PC since it was read is refused.</summary>
    public uint Version { get; set; }
}
