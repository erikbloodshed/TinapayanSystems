using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Products;

/// <summary>What the Products list's search looks in: the products' names, their categories' or their tags'.</summary>
public enum ProductSearchField
{
    Products,
    Categories,
    Tags,
}

/// <summary>
/// The picker beside the Products list's search that says what it looks in (ProductsList.Filters; ProductsListCard draws
/// it): the products' names, their categories' or their tags'. A product shows while what's searched for is in its name,
/// its category's name or one of its tags' names, each in its folder, with only the folders holding one showing. Not a
/// form's edit, so no undo step.
/// </summary>
/// <param name="categories">Every category, by name, as the view binds them: the names a category search looks in.</param>
/// <param name="changed">What follows a change to what's searched: the list shows what it finds (ProductsList.FilterChanged).</param>
public sealed class ProductListFilters(IReadOnlyList<ProductCategory> categories, Action changed) : ObservableState
{
    /// <summary>The picker's choices, as it takes them.</summary>
    public static IReadOnlyList<ProductSearchField?> SearchFields { get; } = [ProductSearchField.Products, ProductSearchField.Categories, ProductSearchField.Tags];

    /// <summary>What the picker shows for <paramref name="field"/>.</summary>
    public static string LabelOf(ProductSearchField? field) => field switch
    {
        ProductSearchField.Categories => "Categories",
        ProductSearchField.Tags => "Tags",
        _ => "Products",
    };

    private ProductSearchField _searchBy = ProductSearchField.Products;
    /// <summary>What the search looks in: the products' names (as it starts), their categories' or their tags'.</summary>
    public ProductSearchField SearchBy
    {
        get => _searchBy;
        set
        {
            if (RaiseAndSetIfChanged(ref _searchBy, value))
            {
                RaisePropertyChanged(nameof(SearchPlaceholder));
                changed();
            }
        }
    }

    /// <summary>The search box's placeholder, saying what it looks in.</summary>
    public string SearchPlaceholder => SearchBy switch
    {
        ProductSearchField.Categories => "Search categories",
        ProductSearchField.Tags => "Search tags",
        _ => "Search products",
    };

    /// <summary>Each category's name, by id, as last read (<see cref="TakeCategories"/>).</summary>
    private Dictionary<int, string> _categoryNames = [];

    /// <summary>Each product's tags' names, by product, as last read (<see cref="TakeTags"/>).</summary>
    private IReadOnlyDictionary<int, string[]> _tagNames = new Dictionary<int, string[]>();

    /// <summary>
    /// What the search looks in now, as a value: the list filters again only when it changes. Searching categories or tags,
    /// the names it looks in are part of it, so a category or tag renamed, or a product tagged or untagged, since shows or
    /// goes as the list reads them again.
    /// </summary>
    public ProductListPicks Picks => new(
        SearchBy,
        SearchBy == ProductSearchField.Categories ? _categoryNames : null,
        SearchBy == ProductSearchField.Tags ? _tagNames : null);

    /// <summary>The categories read again (the screen's category list follows them): a category search looks in their names now.</summary>
    public void TakeCategories()
    {
        Dictionary<int, string> names = categories.ToDictionary(c => c.Id, c => c.Name);
        if (names.Count == _categoryNames.Count && names.All(n => _categoryNames.TryGetValue(n.Key, out var name) && name == n.Value))
        {
            return;
        }

        _categoryNames = names;
        if (SearchBy == ProductSearchField.Categories)
        {
            changed();
        }
    }

    /// <summary>
    /// The tags and which products carry them, read again (ProductsState's load, or a tag typed into a form): a tag search
    /// looks in their names now.
    /// </summary>
    public void TakeTags(IEnumerable<ProductTag> tags, ProductTagIndex index)
    {
        var names = index.NamesByProduct(tags);
        if (names.Count == _tagNames.Count && names.All(n => _tagNames.TryGetValue(n.Key, out var had) && had.SequenceEqual(n.Value)))
        {
            return;
        }

        _tagNames = names;
        if (SearchBy == ProductSearchField.Tags)
        {
            changed();
        }
    }
}

/// <summary>What the Products list's search looks in (<see cref="ProductListFilters.Picks"/>).</summary>
/// <param name="By">The products' names, their categories' or their tags'.</param>
/// <param name="CategoryNames">Each category's name, by id, while searching categories; null otherwise.</param>
/// <param name="TagNames">Each product's tags' names, by product, while searching tags; null otherwise.</param>
public readonly record struct ProductListPicks(
    ProductSearchField By, IReadOnlyDictionary<int, string>? CategoryNames, IReadOnlyDictionary<int, string[]>? TagNames)
{
    /// <summary>Whether <paramref name="search"/>, typed into the list's search, is in what it looks in for <paramref name="product"/>, in any case.</summary>
    public bool Matches(Product product, string search) => By switch
    {
        ProductSearchField.Categories => product.CategoryId is { } id
            && CategoryNames?.GetValueOrDefault(id) is { } category && Holds(category, search),
        ProductSearchField.Tags => TagNames?.GetValueOrDefault(product.Id) is { } tags && tags.Any(tag => Holds(tag, search)),
        _ => Holds(product.Name, search),
    };

    private static bool Holds(string name, string search) => name.Contains(search, StringComparison.CurrentCultureIgnoreCase);
}
