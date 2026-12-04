using System.Globalization;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Pricing;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// A unit a material's cost, or a quantity of it, can be shown in (the Buffered Cost's Per and the header's costs, the Usage
/// Example): its base unit, a standard unit of the base unit's kind (StandardUnitRules: a kilogram of an ingredient, an inch
/// of a tape measured in millimetres), or a pack it's priced in ("sack of 25 kg"), with how many base units it holds.
/// <paramref name="UnitOfMeasureId"/> is the standard unit's or the pack's, null for the base unit: with the size, it's what
/// the choice is (<see cref="Key"/>), whatever it's called, so a unit renamed in Settings is still the one picked.
/// </summary>
public sealed record MeasureChoice(string Name, string Abbreviation, decimal BaseUnitsPerUnit, int? UnitOfMeasureId = null)
{
    /// <summary>The base unit's, or one holding as much: a cost in it is a fraction of a centavo, shown to 4 decimals.</summary>
    public bool IsBaseUnit => BaseUnitsPerUnit == 1m;

    /// <summary>What the choice is, as a pick is kept and compared: its unit of measure and its size, not its name.</summary>
    public (int? UnitOfMeasureId, decimal BaseUnitsPerUnit) Key => (UnitOfMeasureId, BaseUnitsPerUnit);

    /// <summary>
    /// The choices for a material of <paramref name="type"/> and <paramref name="baseUnit"/>: its base unit, the standard units
    /// of its kind among <paramref name="unitsOfMeasure"/>, largest first, then <paramref name="packs"/>, largest first, but
    /// for one holding a single base unit or already offered (a pack of a kilogram, or two rows' bags of 25 kg).
    /// </summary>
    public static List<MeasureChoice> For(
        RawMaterialType type, UnitOfMeasure? baseUnit, IEnumerable<UnitOfMeasure> unitsOfMeasure, IEnumerable<MeasureChoice> packs)
    {
        List<MeasureChoice> choices =
        [
            new(BaseUnitText.NameOf(type, baseUnit), BaseUnitText.AbbreviationOf(type, baseUnit), 1m),
            .. StandardUnitRules.StandardUnitsOf(unitsOfMeasure, type, baseUnit).Select(s => new MeasureChoice(s.Unit.Name, s.Unit.Abbreviation, s.BaseUnitsPerUnit, s.Unit.Id)),
        ];
        foreach (var pack in packs.OrderByDescending(p => p.BaseUnitsPerUnit))
        {
            if (pack.BaseUnitsPerUnit is > 0m and not 1m && !choices.Any(c => c.Key == pack.Key))
            {
                choices.Add(pack);
            }
        }

        return choices;
    }

    /// <summary>
    /// A brand row's pack as Per offers it: "sack of 25 kg", or just "kilogram" for a standard unit's pack, holding what the
    /// row says; null for a price per base unit, or one with no pack or size yet. Its contents' unit is named from
    /// <paramref name="unitsOfMeasure"/>, the base unit's as <paramref name="baseUnitAbbreviation"/>.
    /// </summary>
    public static MeasureChoice? OfPack(BrandPriceRow row, IReadOnlyList<UnitOfMeasure> unitsOfMeasure, string baseUnitAbbreviation)
    {
        if (row is not { PackKey: { } key and not PurchaseUnitChoice.BaseUnitKey, Quantity: > 0m and var size }
            || unitsOfMeasure.FirstOrDefault(u => u.Id == key) is not { } pack)
        {
            return null;
        }

        var contentsUnit = row.ContentsUnitKey is PurchaseUnitChoice.BaseUnitKey or null
            ? baseUnitAbbreviation
            : unitsOfMeasure.FirstOrDefault(u => u.Id == row.ContentsUnitKey)?.Abbreviation ?? baseUnitAbbreviation;
        var name = row.IsContentsFixed ? pack.Name : string.Create(CultureInfo.CurrentCulture, $"{pack.Name} of {row.ContentsQuantity:#,0.####} {contentsUnit}");
        return new MeasureChoice(name, name, size, pack.Id);
    }

    /// <summary>
    /// <paramref name="kept"/> among <paramref name="choices"/>, as they're rebuilt: the same one (by <see cref="Key"/>, so a unit
    /// renamed in Settings is found), else one holding as much (a pack's unit changed, its size not), else its unit of measure
    /// at another size (a pack's contents retyped), else null.
    /// </summary>
    public static MeasureChoice? Find(IReadOnlyList<MeasureChoice> choices, MeasureChoice? kept) =>
        kept is null
            ? null
            : choices.FirstOrDefault(c => c.Key == kept.Key)
                ?? choices.FirstOrDefault(c => c.BaseUnitsPerUnit == kept.BaseUnitsPerUnit)
                ?? (kept.UnitOfMeasureId is { } unitId ? choices.FirstOrDefault(c => c.UnitOfMeasureId == unitId) : null);
}
