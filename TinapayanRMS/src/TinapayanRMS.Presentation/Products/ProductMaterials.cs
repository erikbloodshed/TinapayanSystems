using System.Collections.ObjectModel;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.UseCases.Products;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// What the Products view's forms pick materials from, as last loaded, each list merged in place so a picker keeps its
/// choices (CollectionMerge.MergeFrom): the ingredients for a section's lines, the packaging materials for a packaging
/// line, the shop's Units of Measure, whose standard units a packaging line can be typed in, and the kits a recipe line
/// goes in.
/// </summary>
public sealed class ProductMaterials
{
    /// <summary>The ingredients only, for a sub-recipe's lines: packaging never goes in a recipe.</summary>
    public ObservableCollection<RawMaterial> Ingredients { get; } = [];

    /// <summary>The packaging materials only: ingredients never go on a packaging line.</summary>
    public ObservableCollection<RawMaterial> PackagingMaterials { get; } = [];

    /// <summary>The shop's Units of Measure, whose standard units a packaging line can be typed in (PricedPackagingLine.UnitChoices).</summary>
    public ObservableCollection<UnitOfMeasure> UnitsOfMeasure { get; } = [];

    /// <summary>The kits, in their order, which a recipe line's Kit column offers.</summary>
    public ObservableCollection<Kit> Kits { get; } = [];

    /// <summary>The lists as <paramref name="read"/> has them.</summary>
    internal void Merge(ProductsLoad read)
    {
        Ingredients.MergeFrom([.. read.RawMaterials.Where(m => m.Type == RawMaterialType.Ingredient).OrderBy(m => m.Name)], m => m.Id);
        PackagingMaterials.MergeFrom([.. read.RawMaterials.Where(m => m.Type == RawMaterialType.Packaging).OrderBy(m => m.Name)], m => m.Id);
        UnitsOfMeasure.MergeFrom([.. read.UnitsOfMeasure.OrderBy(u => u.Name)], u => u.Id);
        Kits.MergeFrom(read.Kits, k => k.Id);
    }
}
