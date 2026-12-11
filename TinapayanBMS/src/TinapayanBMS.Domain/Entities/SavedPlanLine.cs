namespace TinapayanBMS.Domain.Entities;

/// <summary>
/// One line of a <see cref="SavedPlan"/>: an RMS product and how many of its sellable units to make. A product can be on
/// more than one line, as on the screen, where its units are added together.
/// </summary>
public sealed class SavedPlanLine
{
    public int Id { get; set; }

    public int SavedPlanId { get; set; }

    /// <summary>Where the line sits in the plan, from 0.</summary>
    public int SortOrder { get; set; }

    /// <summary>The RMS product, by its id in the copy (RecipeProduct).</summary>
    public int ProductId { get; set; }

    /// <summary>Its name when the plan was saved, for when the copy no longer has it.</summary>
    public string ProductName { get; set; } = string.Empty;

    /// <summary>Sellable units to make: pieces, or boxes for a product sold by the box. Always more than 0.</summary>
    public decimal Units { get; set; }

    /// <summary>
    /// The sellable units actually made, typed once the plan's been baked (RMS, 2026-10-29: record actual results); null
    /// until then. Production Results sets it against <see cref="Units"/>.
    /// </summary>
    public decimal? MadeUnits { get; set; }

    /// <summary>Of <see cref="MadeUnits"/>, how many were left over unsold; null when not recorded.</summary>
    public decimal? LeftoverUnits { get; set; }

    /// <summary>On a Production Schedule: the shift it's made in ("AM", "1st").</summary>
    public string? Shift { get; set; }

    /// <summary>On a Production Schedule: the line or oven it's made on.</summary>
    public string? LineOrOven { get; set; }
}
