using System.Collections.ObjectModel;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// The pickers under the Products list's toolbar that narrow it to some products (ProductsList.Filters; ProductsListCard
/// draws them): the category filter. Each shows only the products it takes, in their folders, as a search shows its
/// matches; with the search, a product has to match them all. None is a form's edit, so none is an undo step.
/// </summary>
/// <param name="categories">Every category, by name, as the view binds them: the category filter's choices.</param>
/// <param name="changed">What follows a pick changing: the list shows what the filters take (ProductsList.FilterChanged).</param>
public sealed class ProductListFilters(IReadOnlyList<ProductCategory> categories, Action changed) : ObservableState
{
    private ProductCategoryFilter _categoryFilter = new ProductCategoryFilter.All();
    /// <summary>
    /// The list's category filter: every product, or only a category's (or the uncategorized ones), each in its folder,
    /// with only the folders holding one showing, as a search shows its matches. With the search, both have to match.
    /// </summary>
    public ProductCategoryFilter CategoryFilter
    {
        get => _categoryFilter;
        set
        {
            var filter = value ?? new ProductCategoryFilter.All();
            if (RaiseAndSetIfChanged(ref _categoryFilter, filter))
            {
                changed();
            }
        }
    }

    /// <summary>The category filter's choices: All categories, each category by name, then Uncategorized.</summary>
    public ObservableCollection<ProductCategoryFilter> CategoryFilters { get; } = [new ProductCategoryFilter.All(), new ProductCategoryFilter.Uncategorized()];

    /// <summary>What the filters pick now, as a value: the list filters again only when it changes.</summary>
    public ProductListPicks Picks => new(CategoryFilter);

    /// <summary>Whether a filter is on: the list shows only some products.</summary>
    public bool IsOn => Picks.IsOn;

    /// <summary>
    /// The category filter's choices follow the categories: one renamed keeps its place picked, under its new name, and the
    /// filter on one deleted goes back to All categories.
    /// </summary>
    public void RefreshCategoryFilters()
    {
        var choices = ProductCategoryFilter.ChoicesFor(categories);
        if (choices.SequenceEqual(CategoryFilters))
        {
            return;
        }

        var picked = CategoryFilter switch
        {
            ProductCategoryFilter.Category category => choices.OfType<ProductCategoryFilter.Category>().FirstOrDefault(c => c.Id == category.Id),
            ProductCategoryFilter.All or ProductCategoryFilter.Uncategorized => CategoryFilter,
        };
        CategoryFilters.Clear();
        foreach (var choice in choices)
        {
            CategoryFilters.Add(choice);
        }

        CategoryFilter = picked ?? new ProductCategoryFilter.All();
    }

    /// <summary>Every filter back on all products, for a row the list has to show.</summary>
    public void Clear() => CategoryFilter = new ProductCategoryFilter.All();
}

/// <summary>What the Products list's filters pick (<see cref="ProductListFilters.Picks"/>): a product shows when each takes it.</summary>
/// <param name="Category">The category filter's pick.</param>
public readonly record struct ProductListPicks(ProductCategoryFilter Category)
{
    /// <summary>Whether a filter is on: the list shows only some products.</summary>
    public bool IsOn => Category is not ProductCategoryFilter.All;

    /// <summary>Whether every filter takes <paramref name="product"/>.</summary>
    public bool Shows(Product product) => Category.Shows(product);
}
