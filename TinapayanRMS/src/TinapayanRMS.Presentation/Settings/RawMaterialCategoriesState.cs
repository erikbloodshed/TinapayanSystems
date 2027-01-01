using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.UseCases.RawMaterials;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Material Categories page: the raw material categories, each for ingredients, made ingredients or packaging,
/// as a table typed straight into (LookupTableState).
/// </summary>
public sealed class RawMaterialCategoriesState(IRawMaterialCategoryEditor editor, ILogger logger)
    : LookupTableState<RawMaterialCategoryRow, RawMaterialCategory>(editor, logger)
{
    /// <summary>The Type pickers' choices, as the picker takes them: a blank row's shows none.</summary>
    public IReadOnlyList<RawMaterialCategoryType?> Types { get; } = [.. Enum.GetValues<RawMaterialCategoryType>().Select(t => (RawMaterialCategoryType?)t)];

    protected override string SavedText => "Material categories saved.";

    protected override RawMaterialCategoryRow CreateRow() => new();

    protected override string DeleteQuestion(IReadOnlyList<string> names) => names.Count == 1
        ? $"Delete the {names[0]} category? This cannot be undone."
        : $"Delete the {Listed(names)} categories? This cannot be undone.";
}
