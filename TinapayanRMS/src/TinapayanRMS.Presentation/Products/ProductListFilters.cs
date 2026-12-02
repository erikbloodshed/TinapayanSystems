using System.Collections.ObjectModel;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// The pickers under the Products list's toolbar that narrow it to some products (ProductsList.Filters; ProductsListCard
/// draws them): the category filter and the tag filter. Each shows only the products it takes, in their folders, as a
/// search shows its matches; with the search, a product has to match them all. None is a form's edit, so none is an undo
/// step.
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

    private ProductTagFilter _tagFilter = new ProductTagFilter.All();
    /// <summary>
    /// The list's tag filter: every product, or only those carrying a tag (or none), each in its folder, as the category
    /// filter shows a category's. With the search and the category filter, all have to match.
    /// </summary>
    public ProductTagFilter TagFilter
    {
        get => _tagFilter;
        set
        {
            var filter = value ?? new ProductTagFilter.All();
            if (RaiseAndSetIfChanged(ref _tagFilter, filter))
            {
                changed();
            }
        }
    }

    /// <summary>The tag filter's choices: All tags, each tag by name, then Untagged.</summary>
    public ObservableCollection<ProductTagFilter> TagFilters { get; } = [new ProductTagFilter.All(), new ProductTagFilter.Untagged()];

    /// <summary>Which tags each product carries, as the view last read them (<see cref="TakeTags"/>).</summary>
    private ProductTagIndex _tagIndex = ProductTagIndex.Empty;

    /// <summary>
    /// What the filters pick now, as a value: the list filters again only when it changes. With a tag picked, the index it
    /// goes by is part of it, so products tagged or untagged since show or go.
    /// </summary>
    public ProductListPicks Picks => new(CategoryFilter, TagFilter, TagFilter is ProductTagFilter.All ? null : _tagIndex);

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

    /// <summary>
    /// The tags read again (ProductsState's load, or one typed into a form): the tag filter's choices follow them, as the
    /// category filter's follow the categories, and with a tag picked, the products it shows follow which carry it now.
    /// </summary>
    public void TakeTags(IEnumerable<ProductTag> tags, ProductTagIndex index)
    {
        var linksChanged = !index.HasSameLinksAs(_tagIndex);
        _tagIndex = index;

        var choices = ProductTagFilter.ChoicesFor(tags);
        if (!choices.SequenceEqual(TagFilters))
        {
            var picked = TagFilter switch
            {
                ProductTagFilter.Tag tag => choices.OfType<ProductTagFilter.Tag>().FirstOrDefault(t => t.Id == tag.Id),
                ProductTagFilter.All or ProductTagFilter.Untagged => TagFilter,
            };
            TagFilters.Clear();
            foreach (var choice in choices)
            {
                TagFilters.Add(choice);
            }

            if (picked != TagFilter)
            {
                // A rename or a delete: the setter refilters the list.
                TagFilter = picked ?? new ProductTagFilter.All();
                return;
            }
        }

        // The page redraws the choices with the view's load or the form that added one; the list filters again only for
        // links changed under a tag picked.
        if (linksChanged && TagFilter is not ProductTagFilter.All)
        {
            changed();
        }
    }

    /// <summary>Every filter back on all products, for a row the list has to show.</summary>
    public void Clear()
    {
        CategoryFilter = new ProductCategoryFilter.All();
        TagFilter = new ProductTagFilter.All();
    }
}

/// <summary>What the Products list's filters pick (<see cref="ProductListFilters.Picks"/>): a product shows when each takes it.</summary>
/// <param name="Category">The category filter's pick.</param>
/// <param name="Tag">The tag filter's pick.</param>
/// <param name="TagIndex">Which tags each product carries, while a tag filter is on; null with none.</param>
public readonly record struct ProductListPicks(ProductCategoryFilter Category, ProductTagFilter Tag, ProductTagIndex? TagIndex)
{
    /// <summary>Whether a filter is on: the list shows only some products.</summary>
    public bool IsOn => Category is not ProductCategoryFilter.All || Tag is not ProductTagFilter.All;

    /// <summary>Whether every filter takes <paramref name="product"/>.</summary>
    public bool Shows(Product product) => Category.Shows(product) && (TagIndex is null || Tag.Shows(TagIndex.Of(product.Id)));
}
