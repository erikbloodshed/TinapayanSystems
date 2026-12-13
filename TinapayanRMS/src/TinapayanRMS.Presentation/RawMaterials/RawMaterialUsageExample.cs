using System.Collections.ObjectModel;
using DynamicData;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Pricing;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// The Raw Materials screen's Usage Example tab (through RawMaterialForm.UsageExample): what a quantity of a material,
/// in one of its units, costs as saved and buffered. It starts on the material picked, and any other can be picked; it isn't
/// part of the form, so nothing in it is an edit to save.
/// </summary>
public sealed class RawMaterialUsageExample : ObservableState
{
    private readonly IReadOnlyList<UnitOfMeasure> _unitsOfMeasure;

    /// <summary>The packs the form's material is priced in, as saved (<see cref="ShowPacks"/>), by that material's id.</summary>
    private (int? MaterialId, IReadOnlyList<MeasureChoice> Packs) _packs = (null, []);

    /// <summary>The unit the choices last started on, with nothing to keep (ReplaceUnitOptions).</summary>
    private MeasureChoice? _startedOn;

    /// <param name="unitsOfMeasure">Every unit of measure, as the screen last loaded them, for each material's standard units.</param>
    public RawMaterialUsageExample(IReadOnlyList<UnitOfMeasure> unitsOfMeasure)
    {
        _unitsOfMeasure = unitsOfMeasure;
        ReplaceUnitOptions(null, kept: null);
        CalculateCommand = ScreenCommand.Of(Calculate, () => Material is not null && Unit is not null && Quantity > 0);
    }

    /// <summary>The material costed: picked (<see cref="Pick"/>), or a load's fresh copy of it (<see cref="Refresh"/>).</summary>
    public RawMaterial? Material
    {
        get;
        private set => RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Another material picked: it brings its own units, and the example goes.</summary>
    public void Pick(RawMaterial? material)
    {
        if (material != Material)
        {
            Material = material;
            ReplaceUnitOptions(material, kept: null);
            InputsEdited();
        }
    }

    public decimal Quantity
    {
        get;
        set
        {
            if (RaiseAndSetIfChanged(ref field, value))
            {
                InputsEdited();
            }
        }
    } = 1m;

    /// <summary>
    /// The units <see cref="Material"/> can be counted in: its base unit, the standard units of its kind, and, for the form's
    /// own material, each pack it's priced in (MeasureChoice.For).
    /// </summary>
    public ObservableCollection<MeasureChoice> UnitOptions { get; } = [];

    public MeasureChoice? Unit
    {
        get;
        set
        {
            if (RaiseAndSetIfChanged(ref field, value))
            {
                InputsEdited();
            }
        }
    }

    public UsageExampleResult? Result
    {
        get;
        private set => RaiseAndSetIfChanged(ref field, value);
    }

    public ScreenCommand CalculateCommand { get; }

    /// <summary>A worked-out example belongs to the inputs it was worked out from, so it goes as they're changed.</summary>
    private void InputsEdited() => Result = null;

    /// <summary>
    /// A load's fresh copy of the material picked (<paramref name="material"/>). Its units are worked out again, keeping
    /// <paramref name="keptUnit"/> where there's one like it, the same material's too: a unit of measure added, renamed or
    /// deleted in Settings leaves its row as it was. The result goes with another material, or another unit.
    /// </summary>
    public void Refresh(RawMaterial? material, MeasureChoice? keptUnit)
    {
        var previous = Material;
        Material = material;
        ReplaceUnitOptions(Material, keptUnit);
        if (!ReferenceEquals(previous, Material))
        {
            Result = null;
        }
    }

    /// <summary>
    /// The packs the form's material <paramref name="materialId"/> is priced in, as its saved brand prices have them, which
    /// it offers beside its standard units; the unit picked stays while it's still offered.
    /// </summary>
    public void ShowPacks(int? materialId, IEnumerable<MeasureChoice> packs)
    {
        _packs = (materialId, [.. packs]);
        if (Material is { } material && material.Id == materialId)
        {
            var kept = Unit;
            ReplaceUnitOptions(material, kept);
            if (Unit != kept)
            {
                InputsEdited();
            }
        }
    }

    /// <summary>
    /// The unit choices for <paramref name="material"/>. Keeps the unit picked before (<paramref name="kept"/>, or one holding
    /// as much) when there was one; otherwise starts on the largest. A unit it started on that nobody picked since follows the
    /// largest, so the packs arriving with the material's details (<see cref="ShowPacks"/>) move it onto the largest pack.
    /// </summary>
    private void ReplaceUnitOptions(RawMaterial? material, MeasureChoice? kept)
    {
        kept = kept?.Key == _startedOn?.Key ? null : kept;
        List<MeasureChoice> choices = material is null
            ? []
            : MeasureChoice.For(material.Type, material.BaseUnit, _unitsOfMeasure, material.Id == _packs.MaterialId ? _packs.Packs : []);
        var unit = MeasureChoice.Find(choices, kept) ?? choices.MaxBy(c => c.BaseUnitsPerUnit);
        if (kept is null)
        {
            _startedOn = unit;
        }

        if (choices.SequenceEqual(UnitOptions) && Unit == unit)
        {
            return;
        }

        UnitOptions.Clear();
        UnitOptions.AddRange(choices);
        Unit = unit;
    }

    private void Calculate()
    {
        var material = Material!;
        var unit = Unit!;
        var baseQuantity = UnitConversionRules.ToBaseQuantity(Quantity, unit.BaseUnitsPerUnit);
        Result = new UsageExampleResult(
            $"Cost for {Quantity:#,0.####} {unit.Abbreviation} of {material.Name}",
            baseQuantity,
            BaseUnitText.AbbreviationOf(material),
            material.CostPerBaseUnit,
            baseQuantity * material.CostPerBaseUnit,
            // What the fixed buffered cost comes to over the cost, which drifts from the percent as prices move.
            material.CostPerBaseUnit > 0
                ? Math.Round(RawMaterialRules.CostBufferPercentOf(material.CostPerBaseUnit, material.BufferedCostPerBaseUnit), 2, MidpointRounding.AwayFromZero)
                : material.CostBufferPercent,
            baseQuantity * material.BufferedCostPerBaseUnit);
    }
}
