using System.Collections.ObjectModel;
using DynamicData;
using DynamicData.Binding;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Presentation.SubRecipes;

/// <summary>
/// A packaging set's lines on the Sub-Recipes screen (through SubRecipesState.PackagingSet): how much of each
/// packaging material one set takes, typed straight into its table, and what the set costs, which follows them. It shows
/// them as saved, keeps and puts them back for an undo step, prices them, and reads them as Save writes them. The screen
/// keeps the undo history, the Remove Line its recipe's table shares, and says when their materials were read again.
/// </summary>
public sealed class SubRecipePackagingSet : ObservableState
{
    private readonly IReadOnlyList<RawMaterial> _packagingMaterials;
    private readonly IReadOnlyList<UnitOfMeasure> _unitsOfMeasure;

    /// <summary>What one set costs, worked out from the lines when read.</summary>
    private readonly Derived<decimal> _cost;

    /// <param name="packagingMaterials">The packaging materials as the screen last loaded them, which a line prices itself from.</param>
    /// <param name="unitsOfMeasure">The business's Units of Measure as the screen last loaded them, whose standard units a line offers.</param>
    /// <param name="updates">The screen's derived updates, so an undo putting the lines back points them at their materials once.</param>
    public SubRecipePackagingSet(IReadOnlyList<RawMaterial> packagingMaterials, IReadOnlyList<UnitOfMeasure> unitsOfMeasure, DerivedUpdates updates)
    {
        _packagingMaterials = packagingMaterials;
        _unitsOfMeasure = unitsOfMeasure;

        // A line prices itself as its material is picked, and the set's cost follows any change to the lines.
        Lines.ToObservableChangeSet()
            .AutoRefresh(l => l.PackagingMaterialId)
            .Subscribe(_ => updates.Run(ResolveRows));
        _cost = new Derived<decimal>(() => Lines.Sum(l => l.CostPerUnit), () => RaisePropertyChanged(nameof(Cost)));
        RowChanges.OnAnyChange(Lines, _cost.Invalidate);
    }

    /// <summary>The set's lines, typed straight into the table: how much of each material one set takes.</summary>
    public ObservableCollection<PackagingLineRow> Lines { get; } = [];

    /// <summary>The line the table's add row edits: it prices itself as its material is picked.</summary>
    public Func<PackagingLineRow> NewLine => () => new PackagingLineRow(FindMaterial, _unitsOfMeasure);

    private PackagingLineRow? _selectedLine;
    public PackagingLineRow? SelectedLine
    {
        get => _selectedLine;
        set => RaiseAndSetIfChanged(ref _selectedLine, value);
    }

    /// <summary>What one packaging set costs, at its materials' buffered costs: a linking product's packaging per piece.</summary>
    public decimal Cost => _cost.Value;

    /// <summary>A packaging material as the screen last loaded it, for a line that prices itself.</summary>
    private RawMaterial? FindMaterial(int id) => _packagingMaterials.FirstOrDefault(m => m.Id == id);

    /// <summary>The lines price themselves as their material is picked, at the materials as the screen last read them.</summary>
    public void ResolveRows() => PackagingLineRow.Resolve(Lines, _packagingMaterials.ToDictionary(m => m.Id));

    /// <summary>No lines, and none picked: a new sub-recipe's form.</summary>
    public void Clear()
    {
        SelectedLine = null;
        Lines.Clear();
    }

    /// <summary>The set's lines as saved, each finding its material as the screen last loaded it.</summary>
    public void Show(IEnumerable<SubRecipePackagingLine> saved)
    {
        var packagingById = _packagingMaterials.ToDictionary(m => m.Id);
        SelectedLine = null;
        Lines.Clear();
        Lines.AddRange(saved.Select(l => new PackagingLineRow(packagingById.GetValueOrDefault(l.PackagingMaterialId) ?? l.PackagingMaterial!, l.QtyPerSet, l.UnitOfMeasure, _unitsOfMeasure)));
    }

    /// <summary>The lines as an undo step keeps them.</summary>
    public IReadOnlyList<PackagingLineSnapshot> Capture() => [.. Lines.Select(PackagingLineSnapshot.Of)];

    /// <summary>The lines an undo step kept, in place of those showing.</summary>
    public void Restore(IEnumerable<PackagingLineSnapshot> lines)
    {
        Lines.Clear();
        foreach (var line in lines)
        {
            Lines.Add(PackagingLineRow.Restore(line, FindMaterial, _unitsOfMeasure));
        }
    }

    /// <summary>The lines as Save writes them, those filled in; a line half filled in is refused (BusinessRuleException).</summary>
    public List<(int PackagingMaterialId, int? UnitOfMeasureId, decimal QtyPerUnit)> CurrentLines() =>
        [.. PackagingLineRow.CompleteLines(Lines, "set").Select(l => (l.PackagingMaterial.Id, l.UnitOfMeasureId, l.QtyPerUnit))];
}
