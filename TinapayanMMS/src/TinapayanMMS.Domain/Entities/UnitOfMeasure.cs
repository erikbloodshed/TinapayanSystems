namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A unit the warehouse counts, purchases or issues in (Settings → Units of Measure, docs/adr/0021): kg, sack, tray. An item
/// picks its units from this list, never types them, so "kg" and "Kg" can't both be. Name and abbreviation each unique,
/// ignoring case. A unit an item uses can't be deleted.
/// </summary>
public sealed class UnitOfMeasure
{
    public const int NameMaxLength = 50;
    public const int AbbreviationMaxLength = 10;

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Abbreviation { get; set; } = string.Empty;
}
