using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Products;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Product Tags page: the labels products carry to be found together across categories and folders, as a table
/// typed straight into (LookupTableState): renamed here, or deleted, which takes a tag off its products. A tag is mostly
/// added by typing it into a product's Tags box.
/// </summary>
public sealed class ProductTagsState(IProductTagEditor editor, ILogger logger)
    : LookupTableState<ProductTagRow, ProductTag>(editor, logger)
{
    protected override string SavedText => "Product tags saved.";

    protected override ProductTagRow CreateRow() => new();

    protected override string DeleteQuestion(IReadOnlyList<string> names) => names.Count == 1
        ? $"Delete the {names[0]} tag? Its products lose the tag. This cannot be undone."
        : $"Delete the {Listed(names)} tags? Their products lose them. This cannot be undone.";
}
