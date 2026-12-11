using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Pricing;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// A choice in a picker of what to link or copy. In the section form's (Add Sub-Recipe's Link and Copy, and a linked
/// section's change of link), a recipe sub-recipe, "Chocolate Glaze — Sub-Recipes (Glaze)" (DisplayName). In the
/// Packaging tab's Link and Copy, packaging: a packaging set, "Gift Box Set — packaging set", or another product's,
/// "Cream Loaf — product" (PackagingSourceName).
/// </summary>
public sealed class LinkableSubRecipeOption
{
    /// <summary>A sub-recipe: a recipe, or a packaging set (one in the Packaging role).</summary>
    public LinkableSubRecipeOption(SubRecipe subRecipe)
    {
        SubRecipe = subRecipe;
        if (subRecipe.Role?.IsPackaging == true)
        {
            PackagingTarget = new PackagingLinkTarget.Set(subRecipe.Id, subRecipe.Name);
        }
    }

    /// <summary>Another product's packaging, whatever it is: its own lines, or what it links in turn.</summary>
    public LinkableSubRecipeOption(Product product)
    {
        PackagingTarget = new PackagingLinkTarget.OtherProduct(product.Id, product.Name);
    }

    /// <summary>The sub-recipe, or null for another product's packaging.</summary>
    public SubRecipe? SubRecipe { get; }

    /// <summary>What the product's packaging would link or copy, or null for a recipe.</summary>
    public PackagingLinkTarget? PackagingTarget { get; }

    /// <summary>A sub-recipe's id, or another product's id negated: one key for the picker's merge.</summary>
    public int Key => SubRecipe?.Id ?? PackagingTarget!.Key;

    public string DisplayName => SubRecipe is null
        ? $"Packaging — {PackagingTarget!.Name}"
        : $"{SubRecipe.Name} — {SubRecipe.OwnerProduct?.Name ?? PricedSection.StandaloneSourceName} ({SubRecipe.Role?.Name})";

    /// <summary>What the Packaging tab's Link and Copy picker shows for packaging: "Gift Box Set — packaging set", "Cream Loaf — product".</summary>
    public string PackagingSourceName => SubRecipe is null ? $"{PackagingTarget!.Name} — product" : $"{SubRecipe.Name} — packaging set";
}
