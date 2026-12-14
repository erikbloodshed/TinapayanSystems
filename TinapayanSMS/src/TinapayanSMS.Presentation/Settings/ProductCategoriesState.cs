using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.Domain.Entities;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.Settings;

/// <summary>
/// Settings' Product Categories page: the categories the Products list files products in, each with the code format a new product
/// in it takes its code from (BRD-#### gives BRD-0001, then BRD-0002), as a table typed straight into
/// (LookupTableState). Renaming a category renames its products'; deleting one leaves its products uncategorized. A
/// category is also added by typing it into a product's Category picker.
/// </summary>
public sealed class ProductCategoriesState(IProductCategoryRepository categories, ILogger logger)
    : LookupTableState<ProductCategoryRow, ProductCategory>(categories, logger)
{
    protected override string SavedText => "Product categories saved. A new product takes its code from its category's code format.";

    protected override ProductCategoryRow CreateRow() => new();

    protected override string DeleteQuestion(IReadOnlyList<string> names) => names.Count == 1
        ? $"Delete the {names[0]} category? Its products are left uncategorized. This can't be undone."
        : $"Delete the {Listed(names)} categories? Their products are left uncategorized. This can't be undone.";
}
