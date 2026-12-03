using System.Collections.ObjectModel;
using DynamicData;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Pricing;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>What the Alternative Units tab asks of its draft (RawMaterialDraft), on top of the undo recorder its steps go in.</summary>
public interface IRawMaterialUnitsHost : IUndoRecorder
{
    /// <summary>The form's type: a packaging material's base unit is its own, an ingredient's the gram.</summary>
    RawMaterialType EditingType { get; }

    /// <summary>The form's base unit, for a packaging material: what the units' multipliers are in.</summary>
    UnitOfMeasure? EditingBaseUnit { get; }

    /// <summary>The base unit's abbreviation, as the form shows it: "g", or a packaging material's own.</summary>
    string BaseUnitAbbreviation { get; }

    /// <summary>The units changed (one taken out): what the buffered cost shows in them follows.</summary>
    void UnitsChanged();
}

/// <summary>
/// A material's alternative units on the Raw Materials screen (through RawMaterialForm.Units; AlternativeUnits draws
/// them): each a unit of measure and how many base units it holds, typed straight into the table, saved with the material.
/// No price is in them: each brand price has a pack of its own (BrandPriceRow).
/// </summary>
public sealed class RawMaterialUnits : ObservableState
{
    private readonly IRawMaterialUnitsHost _host;
    private readonly IReadOnlyList<UnitOfMeasure> _unitsOfMeasure;
    private readonly Action<RawMaterialUnit> _ensureValid;

    /// <param name="host">The draft: its type and base unit, and what follows when a unit goes.</param>
    /// <param name="unitsOfMeasure">Every unit of measure, as the screen last loaded them, which a row's unit is one of.</param>
    /// <param name="ensureValid">Refuses a unit its fields can't be saved as (IRawMaterialEditor.EnsureValid), as each row is checked.</param>
    public RawMaterialUnits(IRawMaterialUnitsHost host, IReadOnlyList<UnitOfMeasure> unitsOfMeasure, Action<RawMaterialUnit> ensureValid)
    {
        _host = host;
        _unitsOfMeasure = unitsOfMeasure;
        _ensureValid = ensureValid;

        // Nothing to confirm: the unit only leaves the list, and is deleted when the material is saved.
        DeleteCommand = ScreenCommand.Of(
            () => host.AsUndoStep(() =>
            {
                var removed = SelectedRow!.Unit;
                Replace([.. Rows.Select(r => r.Unit).Where(u => !ReferenceEquals(u, removed))], selectedUnit: null);
                host.UnitsChanged();
            }),
            () => SelectedRow is not null);
    }

    /// <summary>The form's alternative units, saved or not. Their units are the form's own copies, edited in place.</summary>
    public ObservableCollection<RawMaterialUnitRow> Rows { get; } = [];

    /// <summary>The row picked, which Remove takes out.</summary>
    public RawMaterialUnitRow? SelectedRow
    {
        get;
        set => RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>
    /// The row the table's add row edits: one that names its unit as soon as it's picked and shows the current base unit,
    /// which a row the table made itself couldn't.
    /// </summary>
    public Func<RawMaterialUnitRow> NewRow => () => new RawMaterialUnitRow(new RawMaterialUnit(), _host.BaseUnitAbbreviation, FindUnitOfMeasure, StandardMultiplierOf);

    /// <summary>Removes the unit picked from the form; Save deletes it.</summary>
    public ScreenCommand DeleteCommand { get; }

    /// <summary>Set while the screen itself replaces or changes the rows, so only the user's edits count as edits.</summary>
    public bool IsSyncing { get; private set; }

    /// <summary>The form's units, from <paramref name="material"/>'s saved ones (none for a new material).</summary>
    public void Load(RawMaterial? material)
    {
        // Copies, since the form edits its units in place and the cached material must stay as saved.
        // Each points at the Units of Measure list's own object, which refreshes keep current.
        var units = (material?.Units ?? []).Select(u => new RawMaterialUnit
        {
            Id = u.Id,
            RawMaterialId = u.RawMaterialId,
            UnitOfMeasureId = u.UnitOfMeasureId,
            UnitOfMeasure = _unitsOfMeasure.FirstOrDefault(m => m.Id == u.UnitOfMeasureId) ?? u.UnitOfMeasure,
            BaseUnitsPerUnit = u.BaseUnitsPerUnit,
            Description = u.Description,
        });

        Replace([.. units], selectedUnit: null);
    }

    /// <summary>The rows as <paramref name="units"/>, with <paramref name="selectedUnit"/>'s picked, without that counting as the user's edit.</summary>
    public void Replace(IReadOnlyList<RawMaterialUnit> units, RawMaterialUnit? selectedUnit)
    {
        var baseUnitAbbreviation = BaseUnitText.AbbreviationOf(_host.EditingType, _host.EditingBaseUnit);
        Sync(() =>
        {
            SelectedRow = null;
            Rows.Clear();
            Rows.AddRange(units.Select(u => new RawMaterialUnitRow(u, baseUnitAbbreviation, FindUnitOfMeasure, StandardMultiplierOf)));
            SelectedRow = Rows.FirstOrDefault(r => ReferenceEquals(r.Unit, selectedUnit));
        });
    }

    /// <summary>Changes the rows for the user without that counting as their edit.</summary>
    public void Sync(Action change)
    {
        IsSyncing = true;
        try
        {
            change();
        }
        finally
        {
            IsSyncing = false;
        }
    }

    /// <summary>
    /// Tells each row the base unit, which its multiplier is in, without replacing the rows the table is showing. A standard
    /// unit's fixed multiplier follows it: a new packaging material's inch is 25.4 over millimetres, 2.54 over centimetres.
    /// </summary>
    public void UpdateBaseUnit()
    {
        var baseUnitAbbreviation = BaseUnitText.AbbreviationOf(_host.EditingType, _host.EditingBaseUnit);
        foreach (var row in Rows)
        {
            row.BaseUnitAbbreviation = baseUnitAbbreviation;
            row.ApplyStandardMultiplier();
        }
    }

    /// <summary>Each row points at its refreshed unit of measure, so one renamed in Settings shows its new name.</summary>
    public void RefreshUnitsOfMeasure()
    {
        foreach (var row in Rows)
        {
            row.RefreshUnitOfMeasure();
        }
    }

    public UnitOfMeasure? FindUnitOfMeasure(int id) => _unitsOfMeasure.FirstOrDefault(u => u.Id == id);

    /// <summary>A standard unit's fixed multiplier for the material being edited (StandardUnitRules), or null for one that's typed.</summary>
    public decimal? StandardMultiplierOf(UnitOfMeasure unit) => StandardUnitRules.BaseUnitsPerUnit(unit, _host.EditingType, _host.EditingBaseUnit);

    /// <summary>
    /// The checks the Alternative Units form's Apply used to make, now that units are typed straight into the table: every row
    /// has a unit and a positive multiplier, none is the base unit or repeats another's unit. Throws BusinessRuleException for
    /// the first problem, which RunSafelyAsync shows.
    /// </summary>
    public void EnsureValid()
    {
        var units = Rows.Select(r => r.Unit).ToList();
        foreach (var unit in units)
        {
            if (unit.UnitOfMeasureId <= 0)
            {
                throw new BusinessRuleException("Pick a unit for every alternative unit, or remove the empty row.");
            }

            if (unit.BaseUnitsPerUnit <= 0)
            {
                throw new BusinessRuleException($"Enter how many {_host.BaseUnitAbbreviation} are in one {unit.UnitOfMeasure?.Name ?? "unit"} (Alternative Units).");
            }

            _ensureValid(unit);

            RawMaterialRules.EnsureNotTheBaseUnit(_host.EditingType == RawMaterialType.Packaging ? _host.EditingBaseUnit?.Id : null, unit.UnitOfMeasureId);
            RawMaterialRules.EnsureUnitNotAlreadyAdded(units.Any(u => !ReferenceEquals(u, unit) && u.UnitOfMeasureId == unit.UnitOfMeasureId));
        }
    }

    /// <summary>The rows as an undo step keeps them: each unit by its id, as well as its unit of measure and multiplier.</summary>
    public IReadOnlyList<UnitRowSnapshot> Capture() =>
    [
        .. Rows.Select(r => new UnitRowSnapshot(r.Unit.Id, r.Unit.RawMaterialId, r.UnitOfMeasureId, r.BaseUnitsPerUnit, r.BaseUnitAbbreviation)),
    ];

    /// <summary>
    /// The rows an undo step kept, in place of the table's. A unit row writes straight through to the stored RawMaterialUnit
    /// that Save hands the repository, so each unit comes back as a fresh entity carrying its own Id: one that lost it would be
    /// saved as a new unit and the stored one deleted.
    /// </summary>
    public void Restore(IEnumerable<UnitRowSnapshot> units) =>
        Sync(() =>
        {
            Rows.Clear();
            foreach (var unit in units)
            {
                Rows.Add(new RawMaterialUnitRow(
                    new RawMaterialUnit
                    {
                        Id = unit.Id,
                        RawMaterialId = unit.RawMaterialId,
                        UnitOfMeasureId = unit.UnitOfMeasureId ?? 0,
                        UnitOfMeasure = unit.UnitOfMeasureId is { } id ? FindUnitOfMeasure(id) : null,
                        BaseUnitsPerUnit = unit.BaseUnitsPerUnit,
                    },
                    unit.BaseUnitAbbreviation,
                    FindUnitOfMeasure,
                    StandardMultiplierOf));
            }
        });
}
