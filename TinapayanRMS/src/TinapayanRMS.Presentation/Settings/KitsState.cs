using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Kits tab: the kits a batch's lines are weighed out into ahead of mixing (Main, Dry, Wet, …), in their order,
/// as a table typed straight into (LookupTableState). A row is dragged into its place, and Save writes the order with the
/// rest; a new kit goes where its row is. A kit a line still goes in can't be deleted, which refuses the whole Save.
/// </summary>
public sealed class KitsState(IKitEditor editor, ILogger logger)
    : LookupTableState<KitRow, Kit>(editor, logger)
{
    protected override string SavedText => "Kits saved.";

    protected override bool KeepsOrder => true;

    protected override KitRow CreateRow() => new();

    protected override IEnumerable<KitRow> InOrder(IEnumerable<KitRow> rows) =>
        rows.OrderBy(row => row.SortOrder).ThenBy(row => row.Name, StringComparer.CurrentCulture);

    protected override string DeleteQuestion(IReadOnlyList<string> names) => names.Count == 1
        ? $"Delete the {names[0]} kit? This can't be undone."
        : $"Delete the {Listed(names)} kits? This can't be undone.";
}
