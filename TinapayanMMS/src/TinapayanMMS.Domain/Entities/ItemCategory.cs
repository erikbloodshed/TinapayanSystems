namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// A category items are filed in (Settings → Categories): Flour, Dairy, Packaging. TinapayanSMS's product categories,
/// for items. A category in use can't be deleted.
/// </summary>
public sealed class ItemCategory
{
    public const int NameMaxLength = 60;

    public int Id { get; set; }

    /// <summary>Unique ignoring case.</summary>
    public string Name { get; set; } = string.Empty;
}
