using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Pricing;

namespace TinapayanRMS.Presentation.Shared;

/// <summary>
/// One row of the Recipe Structure's Packaging table and of a packaging set's Lines table, both typed into directly.
/// The grid's material cell sets <see cref="PackagingMaterialId"/>; the screen points <see cref="PackagingMaterial"/>
/// at that material (<see cref="Resolve"/>), which prices the row and fills <see cref="UnitOptions"/>. The quantity is
/// in <see cref="UnitKey"/>'s unit — the material's base unit, or a standard unit of its kind among the business's Units of
/// Measure (StandardUnitRules: an inch of tape measured in millimetres) — and
/// <see cref="BaseQty"/> is what that comes to in base units — never shown, but what the line's total cost is
/// worked out from; <see cref="UnitCost"/> is what one of the *picked* unit costs, which follows <see cref="UnitKey"/>.
/// A row can be half filled in: <see cref="CompleteLines"/> checks them all before they're saved.
/// </summary>
public sealed class PackagingLineRow : ObservableRow
{
    /// <summary>Looks up a packaging material by id as the screen has it; null for a row the screen resolves itself.</summary>
    private readonly Func<int, RawMaterial?>? _findMaterial;

    /// <summary>The business's Units of Measure as the screen last loaded them, whose standard units the row offers.</summary>
    private readonly IReadOnlyList<UnitOfMeasure> _unitsOfMeasure = [];

    /// <summary>
    /// The unit the row was made in (a saved line's), offered whether or not the screen's list has it: a line read in a unit
    /// the row didn't offer would fall back to the base unit, and its quantity would be read in that.
    /// </summary>
    private readonly UnitOfMeasure? _madeIn;

    public PackagingLineRow()
    {
    }

    /// <summary>
    /// A new row that prices itself as soon as its material is picked. The table's add row edits one of these
    /// (LineGrid's NewItem): until it's committed it isn't in the screen's lines, so the screen
    /// can't resolve it.
    /// </summary>
    /// <param name="unitsOfMeasure">The business's Units of Measure, whose standard units the row offers.</param>
    public PackagingLineRow(Func<int, RawMaterial?> findMaterial, IReadOnlyList<UnitOfMeasure> unitsOfMeasure)
    {
        _findMaterial = findMaterial;
        _unitsOfMeasure = unitsOfMeasure;
    }

    /// <param name="qtyPerUnit">How much of the material, in <paramref name="unit"/>, one piece — or one set — takes.</param>
    /// <param name="unit">A standard unit of the material's kind, or null for its base unit.</param>
    /// <param name="unitsOfMeasure">The business's Units of Measure, whose standard units the row offers besides <paramref name="unit"/>.</param>
    public PackagingLineRow(RawMaterial packagingMaterial, decimal qtyPerUnit, UnitOfMeasure? unit = null, IReadOnlyList<UnitOfMeasure>? unitsOfMeasure = null)
    {
        _packagingMaterialId = packagingMaterial.Id;
        _packagingMaterial = packagingMaterial;
        _qtyPerUnit = qtyPerUnit;
        _unitsOfMeasure = unitsOfMeasure ?? [];
        _madeIn = unit;
        _unitOptions = OptionsFor(packagingMaterial, CostBasis.Buffered);
        _unitKey = KeptKey(unit?.Id ?? PackagingUnitChoice.BaseUnitKey, _unitOptions);
    }

    /// <summary>
    /// A saved packaging line as a table row, its quantity in the unit it was entered in. A line saved as pieces per unit
    /// shows as the quantity it comes to, at the same cost, and is saved that way once the packaging changes.
    /// </summary>
    public static PackagingLineRow FromSaved(PackagingLine line, IReadOnlyList<UnitOfMeasure> unitsOfMeasure) =>
        FromSaved(line, CostBasis.Buffered, unitsOfMeasure);

    /// <summary>The same, priced at <paramref name="basis"/>.</summary>
    public static PackagingLineRow FromSaved(PackagingLine line, CostBasis basis, IReadOnlyList<UnitOfMeasure> unitsOfMeasure)
    {
        var authoredValue = line.AuthoredField == PackagingLineAuthoredField.QtyPerUnit ? line.QtyPerUnit : line.UnitsPerPackagingUnit;
        var qtyPerUnit = ProductRules.ReconcileReciprocal(line.AuthoredField, authoredValue).QtyPerUnit;
        return new PackagingLineRow(line.PackagingMaterial!, qtyPerUnit, line.UnitOfMeasure, unitsOfMeasure) { CostBasis = basis };
    }

    /// <summary>
    /// A line an undo step kept (<see cref="PackagingLineSnapshot"/>), as a row again, half filled in if that's how it stood:
    /// the Products screen's packaging and a Sub-Recipes packaging set both put theirs back through here. The material
    /// goes on first: it brings the units the row can be in, and a key it doesn't offer falls back to the base unit, which
    /// would drop a restored unit set the other way round.
    /// </summary>
    public static PackagingLineRow Restore(PackagingLineSnapshot state, Func<int, RawMaterial?> findMaterial, IReadOnlyList<UnitOfMeasure> unitsOfMeasure) =>
        new(findMaterial, unitsOfMeasure)
        {
            PackagingMaterialId = state.PackagingMaterialId,
            UnitKey = state.UnitOfMeasureId ?? PackagingUnitChoice.BaseUnitKey,
            QtyPerUnit = state.QtyPerUnit,
        };

    private CostBasis _costBasis;
    /// <summary>
    /// Which of the material's costs the row is priced at: buffered, as every screen prices packaging, unless the
    /// Products screen has been switched to its unbuffered costs. The unit choices are priced again, and the picked
    /// unit stays.
    /// </summary>
    public CostBasis CostBasis
    {
        get => _costBasis;
        set
        {
            if (RaiseAndSetIfChanged(ref _costBasis, value))
            {
                var key = _unitKey;
                UnitOptions = OptionsFor(_packagingMaterial, value);
                UnitKey = KeptKey(key, _unitOptions);
                RaisePropertyChanged(nameof(UnitCost));
                RaisePropertyChanged(nameof(CostPerUnit));
            }
        }
    }

    private int? _packagingMaterialId;
    public int? PackagingMaterialId
    {
        get => _packagingMaterialId;
        set
        {
            RaiseAndSetIfChanged(ref _packagingMaterialId, value);
            if (_findMaterial is not null)
            {
                PackagingMaterial = value is { } id ? _findMaterial(id) : null;
            }
        }
    }

    private RawMaterial? _packagingMaterial;
    /// <summary>The material <see cref="PackagingMaterialId"/> names, as the screen last loaded it (its BaseUnit loaded).</summary>
    public RawMaterial? PackagingMaterial
    {
        get => _packagingMaterial;
        private set
        {
            RaiseAndSetIfChanged(ref _packagingMaterial, value);
            UnitOptions = OptionsFor(value, _costBasis);
            RaisePropertyChanged(nameof(UnitCost));
            RaisePropertyChanged(nameof(BaseUnitAbbreviation));
            RaisePropertyChanged(nameof(BaseQty));
            RaisePropertyChanged(nameof(CostPerUnit));
        }
    }

    private IReadOnlyList<PackagingUnitChoice> _unitOptions = [];
    /// <summary>
    /// The units this row's quantity can be entered in: the material's base unit first, then the standard units of its
    /// kind, largest first. The grid's unit cell reads them per row, since each row has its own material.
    /// </summary>
    public IReadOnlyList<PackagingUnitChoice> UnitOptions
    {
        get => _unitOptions;
        private set
        {
            RaiseAndSetIfChanged(ref _unitOptions, value);

            // A unit the new material doesn't have falls back to its base unit, so the row is never in a unit
            // that isn't the material's — which the repository would refuse at Save.
            UnitKey = KeptKey(_unitKey, value);
        }
    }

    private int _unitKey = PackagingUnitChoice.BaseUnitKey;
    /// <summary>
    /// The unit the quantity is typed in (a <see cref="PackagingUnitChoice.Key"/>); the base unit until one is picked.
    /// A unit this row's material doesn't have falls back to the base unit — the grid's cell can only offer the
    /// material's own, but a restored undo step or a snapshot carries a key that may no longer fit, and the
    /// repository would refuse it at Save.
    /// </summary>
    public int UnitKey
    {
        get => _unitKey;
        set
        {
            RaiseAndSetIfChanged(ref _unitKey, KeptKey(value, _unitOptions));
            RaisePropertyChanged(nameof(BaseQty));
            RaisePropertyChanged(nameof(UnitCost));
            RaisePropertyChanged(nameof(CostPerUnit));
        }
    }

    /// <summary>The unit as a line stores it: its unit of measure's id, or null for the base unit.</summary>
    public int? UnitOfMeasureId => _unitKey == PackagingUnitChoice.BaseUnitKey ? null : _unitKey;

    private decimal? _qtyPerUnit;
    /// <summary>
    /// How much of the material one piece — or one set — takes, in the row's unit: 1 box, 30 cm of ribbon, 1 roll.
    /// Null until it's typed, so the grid's cell is empty rather than 0.0000 (AllowNullValue).
    /// </summary>
    public decimal? QtyPerUnit
    {
        get => _qtyPerUnit;
        set
        {
            RaiseAndSetIfChanged(ref _qtyPerUnit, value);
            RaisePropertyChanged(nameof(BaseQty));
            RaisePropertyChanged(nameof(CostPerUnit));
        }
    }

    /// <summary>The material's own base unit, which its cost is per; blank until a material is picked.</summary>
    public string BaseUnitAbbreviation => PackagingMaterial is { } material ? BaseUnitText.AbbreviationOf(material) : string.Empty;

    /// <summary>What the typed quantity comes to in the material's base unit: 2 inches of tape measured in millimetres is 50.8.</summary>
    public decimal? BaseQty => ToPriced().BaseQty;

    /// <summary>
    /// What one of the row's currently selected unit costs at <see cref="CostBasis"/> — what the grid's Unit Cost column shows, and
    /// the same figure each <see cref="UnitOptions"/> choice previews in the picker's popup before it's picked.
    /// ₱0.05 for the base unit (a mm of tape), ₱1.27 once inches are picked.
    /// </summary>
    public decimal UnitCost => ToPriced().UnitCost;

    /// <summary>The line's total cost: the quantity in base units at the material's cost per base unit.</summary>
    public decimal CostPerUnit => ToPriced().CostPerUnit;

    /// <summary>Nothing typed into it: the grid's add row left as it was, which isn't a line at all.</summary>
    private bool IsBlank => PackagingMaterialId is null && QtyPerUnit is null or 0m;

    /// <summary>
    /// The material's base unit first, then the standard units of its kind among the screen's Units of Measure and the unit
    /// the row was made in, priced at <paramref name="basis"/>; empty until a material is picked.
    /// </summary>
    private IReadOnlyList<PackagingUnitChoice> OptionsFor(RawMaterial? material, CostBasis basis) =>
        PricedPackagingLine.UnitChoices(
            material,
            _madeIn is { } madeIn && _unitsOfMeasure.All(u => u.Id != madeIn.Id) ? [.. _unitsOfMeasure, madeIn] : _unitsOfMeasure,
            basis);

    /// <summary>The row as it stands, priced at its <see cref="CostBasis"/>: what printouts and saved products read.</summary>
    public PricedPackagingLine ToPriced() =>
        PricedPackagingLine.Price(PackagingMaterialId, PackagingMaterial, QtyPerUnit, _unitOptions.FirstOrDefault(o => o.Key == _unitKey)?.Unit, CostBasis);

    /// <summary><paramref name="key"/> when <paramref name="options"/> still offers it, else the base unit.</summary>
    private static int KeptKey(int key, IReadOnlyList<PackagingUnitChoice> options) =>
        options.Any(o => o.Key == key) ? key : PackagingUnitChoice.BaseUnitKey;

    /// <summary>
    /// Points each row at its material in <paramref name="materialsById"/> (the screen's current copies, so a
    /// refreshed cost shows). A row whose material isn't there keeps the one it has, if it's the same.
    /// </summary>
    public static void Resolve(IEnumerable<PackagingLineRow> rows, IReadOnlyDictionary<int, RawMaterial> materialsById)
    {
        foreach (var row in rows)
        {
            var resolved = row.PackagingMaterialId is { } id
                ? materialsById.GetValueOrDefault(id) ?? (row.PackagingMaterial?.Id == id ? row.PackagingMaterial : null)
                : null;
            if (!ReferenceEquals(resolved, row.PackagingMaterial))
            {
                // The unit survives a re-resolve to the same material: its standard units come back with it.
                var key = row._unitKey;
                row.PackagingMaterial = resolved;
                row.UnitKey = KeptKey(key, row.UnitOptions);
            }
        }
    }

    /// <summary>
    /// The rows as lines, leaving out blank ones. A row with only a material or only a quantity is refused, and so
    /// is a material on two rows, each with a message naming it.
    /// </summary>
    /// <param name="unitNoun">What one of these lines packs, for the messages: "piece", or "set".</param>
    public static IReadOnlyList<(RawMaterial PackagingMaterial, int? UnitOfMeasureId, decimal QtyPerUnit)> CompleteLines(
        IEnumerable<PackagingLineRow> rows, string unitNoun = "piece")
    {
        List<(RawMaterial PackagingMaterial, int? UnitOfMeasureId, decimal QtyPerUnit)> lines = [];
        foreach (var row in rows.Where(r => !r.IsBlank))
        {
            if (row.PackagingMaterial is not { } material)
            {
                throw new BusinessRuleException($"Select the packaging material for the {row.QtyPerUnit:#,0.####} per {unitNoun} line, or delete that line.");
            }

            if (row.QtyPerUnit is not > 0m)
            {
                throw new BusinessRuleException($"Enter how much {material.Name} one {unitNoun} takes, or delete its line.");
            }

            if (lines.Any(l => l.PackagingMaterial.Id == material.Id))
            {
                throw new BusinessRuleException(
                    $"{material.Name} is on two of the same {unitNoun}'s packaging lines — enter its quantity on one line and delete the other.");
            }

            lines.Add((material, row.UnitOfMeasureId, row.QtyPerUnit.Value));
        }

        return lines;
    }
}

/// <summary>
/// One packaging line, by material id rather than the object for the reason <see cref="IngredientLineSnapshot"/> gives,
/// and by its unit of measure's id for the unit it's entered in.
/// </summary>
public readonly record struct PackagingLineSnapshot(int? PackagingMaterialId, int? UnitOfMeasureId, decimal? QtyPerUnit)
{
    /// <summary>A packaging table's row as an undo step, or a version restored, keeps it.</summary>
    public static PackagingLineSnapshot Of(PackagingLineRow row) => new(row.PackagingMaterialId, row.UnitOfMeasureId, row.QtyPerUnit);
}
