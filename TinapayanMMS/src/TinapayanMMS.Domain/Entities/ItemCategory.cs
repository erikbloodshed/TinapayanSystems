namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A category items are filed in (Settings → Categories): Flour, Dairy, Packaging. Its code format, if it has one, is
/// what a new item's code follows: FLR-#### gives FLR-0001, then FLR-0002 (CategoryRules). TinapayanSMS's product
/// categories, for items. A category in use can't be deleted.
/// </summary>
public sealed class ItemCategory
{
    public const int NameMaxLength = 60;
    public const int CodeFormatMaxLength = 20;

    public int Id { get; set; }

    /// <summary>Unique ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>A run of # where the number goes, padded to as many digits: "FLR-####". Null: its items' codes are typed.</summary>
    public string? CodeFormat { get; set; }
}
