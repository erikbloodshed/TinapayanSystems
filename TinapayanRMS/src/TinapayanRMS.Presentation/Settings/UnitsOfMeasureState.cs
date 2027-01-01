using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Units of Measure tab: each unit's name and abbreviation, as a table typed straight into (LookupTableState).
/// </summary>
public sealed class UnitsOfMeasureState(ILookupTableEditor<UnitOfMeasure> editor, ILogger logger)
    : LookupTableState<UnitOfMeasureRow, UnitOfMeasure>(editor, logger)
{
    protected override string SavedText => "Units of measure saved.";

    protected override UnitOfMeasureRow CreateRow() => new();

    protected override string DeleteQuestion(IReadOnlyList<string> names) => $"Delete {Listed(names)}? This cannot be undone.";
}
