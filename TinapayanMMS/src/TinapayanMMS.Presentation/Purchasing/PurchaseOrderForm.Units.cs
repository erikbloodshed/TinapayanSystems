using System.Globalization;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>
/// A line's units: the item's own, and the one a saved line was saved in, which its item may no longer have, its old
/// standard unit, the item's records converted to a new one since (docs/adr/0044). The line keeps it, at the factor it
/// was converted to, until another is picked (PurchaseOrderRules.Normalize).
/// </summary>
public sealed partial class PurchaseOrderForm
{
    /// <summary>The units a line picks from: its item's, and the one it was saved in.</summary>
    public IReadOnlyList<UnitOfMeasureDetail> UnitsFor(PurchaseOrderLineRow row) => row.Item is not { } item
        ? []
        : [.. new int?[] { item.PurchasingUnitId, item.StandardUnitId, item.IssuingUnitId, SavedLineOf(row, item)?.UnitId }.OfType<int>().Distinct()
            .Select(id => Choices.Units.FirstOrDefault(u => u.Id == id)).OfType<UnitOfMeasureDetail>()];

    /// <summary>
    /// What's come in against a line, in its own unit: "3 of 4". A saved line still of its item and unit counts in the factor
    /// it was saved at, which its item may no longer have.
    /// </summary>
    public string ReceivedTextOf(PurchaseOrderLineRow row) =>
        ReceivedFactorOf(row) is { } factor
            ? $"{(row.Received / factor).ToString("#,0.####", CultureInfo.CurrentCulture)} of {row.Quantity?.ToString("#,0.####", CultureInfo.CurrentCulture)}{BackTextOf(row, factor)}"
            : string.Empty;

    /// <summary>The figure <see cref="ReceivedTextOf(PurchaseOrderLineRow)"/> starts with, for its column to be sorted by; none where it says nothing.</summary>
    public decimal? ReceivedOf(PurchaseOrderLineRow row) => ReceivedFactorOf(row) is { } factor ? row.Received / factor : null;

    private decimal? ReceivedFactorOf(PurchaseOrderLineRow row) =>
        ShowsReceived
        && row is { Item: { } item, Unit: { } unit }
        && (SavedFactorOf(row, item, unit.Id) ?? ReceivedLineRow.FactorOf(item, unit.Id)) is > 0m and var factor
            ? factor
            : null;

    // The line as saved, while the row is still of its item.
    private PurchaseOrderLineDetail? SavedLineOf(PurchaseOrderLineRow row, ReceivingItemChoice item) =>
        row.LineId == 0 ? null : _saved?.Lines.FirstOrDefault(l => l.Id == row.LineId && l.ItemId == item.Id);

    // The factor a saved line was saved at, while the row is still of its item and in that unit.
    private decimal? SavedFactorOf(PurchaseOrderLineRow row, ReceivingItemChoice item, int unitId) =>
        SavedLineOf(row, item) is { } saved && saved.UnitId == unitId ? saved.UomFactor : null;
}
