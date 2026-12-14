using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.RawMaterials;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Suppliers page: who purchased materials are bought from, as a table typed straight into (LookupTableState):
/// added, renamed (which renames the supplier on every price, price history entry and Basis naming it) or deleted, which a
/// supplier still named on any of them refuses. A supplier is also added by typing it into a price's Supplier cell.
/// </summary>
public sealed class SuppliersState(ISupplierEditor editor, ILogger logger)
    : LookupTableState<SupplierRow, Supplier>(editor, logger)
{
    protected override string SavedText => "Suppliers saved.";

    protected override SupplierRow CreateRow() => new();

    protected override string DeleteQuestion(IReadOnlyList<string> names) => names.Count == 1
        ? $"Delete the supplier {names[0]}? This can't be undone."
        : $"Delete the suppliers {Listed(names)}? This can't be undone.";
}
