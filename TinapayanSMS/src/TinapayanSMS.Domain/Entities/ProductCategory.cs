namespace TinapayanSMS.Domain.Entities;

/// <summary>
/// A category products are filed in (Breads, Cakes, Pastries), set up in Settings → Product Categories, and the code format a new
/// product in it takes its code from: BRD-#### gives BRD-0001, then BRD-0002. A product holds its category by name
/// (<see cref="Product.Category"/>), so a rename here renames its products' too, and every product's category is one of
/// these.
/// </summary>
public sealed class ProductCategory
{
    public const int NameMaxLength = Product.CategoryMaxLength;

    public const int CodeFormatMaxLength = Product.CodeMaxLength;

    public int Id { get; set; }

    /// <summary>Unique ignoring case.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The pattern a new product's code follows, a run of # where the number goes, padded to as many digits: "BRD-####".
    /// Null for none: its products' codes are typed.
    /// </summary>
    public string? CodeFormat { get; set; }
}
