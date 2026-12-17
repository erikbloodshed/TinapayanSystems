using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.UseCases.Stock;

/// <summary>
/// The lines of a form typed in standard units, as each says which it was typed in: refused when its item's changed
/// since (docs/adr/0044), so a quantity typed in kg is never taken as g. A form saved before the change is refused by its
/// saved time, which the change moves; this is for one never saved, or lines added to it, typed as the change was made.
/// </summary>
internal static class TypedIn
{
    public static async Task EnsureAsync(IItemRepository items, IEnumerable<(int Line, int ItemId, int? UnitId)> lines, CancellationToken cancellationToken)
    {
        var typed = lines.Where(l => l.UnitId is not null).ToList();
        if (typed.Count == 0)
        {
            return;
        }

        var known = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id);
        foreach (var (line, itemId, unitId) in typed)
        {
            if (known.TryGetValue(itemId, out var item))
            {
                UnitConversionRules.EnsureTypedIn(line, item, unitId);
            }
        }
    }
}
