using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Products;
using TinapayanRMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Product Categories page: what the Products list groups products under, a list of its own apart from raw
/// material categories, as a table typed straight into (LookupTableState); deleting a category leaves its products
/// uncategorized. A category can set the Wastage % its products are priced with in place of the business-wide one, and the
/// costing percentages its new products start with and Apply Costing Defaults gives them, and the Warn Below % its
/// products are flagged with, each in place of Settings'.
/// </summary>
public sealed class ProductCategoriesState(IProductCategoryEditor editor, ICostingDefaultsEditor costingDefaults, ILogger logger)
    : LookupTableState<ProductCategoryRow, ProductCategory>(editor, logger)
{
    private CostingDefaults? _defaults;
    /// <summary>
    /// Costing Defaults as last read: what a blank percentage stands for (the business-wide Wastage %, and Costing Defaults'
    /// costing percentages and Warn Below %), shown greyed in its cell; null until the first load.
    /// </summary>
    public CostingDefaults? Defaults
    {
        get => _defaults;
        private set => RaiseAndSetIfChanged(ref _defaults, value);
    }

    protected override string SavedText => "Product categories saved.";

    protected override ProductCategoryRow CreateRow() => new();

    protected override async Task LoadMoreAsync() => Defaults = await costingDefaults.GetAsync(CancellationToken.None);

    protected override string DeleteQuestion(IReadOnlyList<string> names) => names.Count == 1
        ? $"Delete the {names[0]} category? Its products become Uncategorized. This cannot be undone."
        : $"Delete the {Listed(names)} categories? Their products become Uncategorized. This cannot be undone.";
}
