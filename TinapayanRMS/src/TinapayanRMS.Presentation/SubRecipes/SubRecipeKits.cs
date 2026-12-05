using System.Collections.ObjectModel;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Presentation.SubRecipes;

/// <summary>
/// A recipe's lines by the kit each is weighed out into (BatchRules.KitsOf), as the Sub-Recipes form's Kits table shows
/// them: worked out from the lines when read, and again after a load, which may have renamed or reordered the kits.
/// </summary>
public sealed class SubRecipeKits : ObservableState
{
    private readonly ObservableCollection<IngredientLineRow> _lines;
    private readonly IReadOnlyList<Kit> _kits;
    private readonly Derived<IReadOnlyList<KitTotal>> _totals;

    /// <param name="lines">The recipe's lines, the form's batch's.</param>
    /// <param name="kits">The kits, the view's, as last loaded.</param>
    public SubRecipeKits(ObservableCollection<IngredientLineRow> lines, IReadOnlyList<Kit> kits)
    {
        _lines = lines;
        _kits = kits;
        _totals = new Derived<IReadOnlyList<KitTotal>>(Totals, () => RaisePropertyChanged(nameof(Kits)));
        RowChanges.OnAnyChange(lines, _totals.Invalidate);
    }

    /// <summary>Each kit with lines, the batch's own last: how many lines, their grams and their share of the batch.</summary>
    public IReadOnlyList<KitTotal> Kits => _totals.Value;

    /// <summary>Whether a line names a kit: with none, the whole batch is its own kit, and the table isn't worth showing.</summary>
    public bool HasKits => Kits.Any(k => k.Kit is not null);

    /// <summary>
    /// <paramref name="table"/>, one row for each line with an ingredient, with a Kit column, each line's kit or else
    /// <paramref name="ownKitName"/>, the batch's own; as it is while no line names a kit.
    /// </summary>
    internal PrintedTable WithKitColumn(PrintedTable table, string ownKitName)
    {
        if (!HasKits)
        {
            return table;
        }

        var kits = _kits.ToDictionary(k => k.Id, k => k.Name);
        var lines = _lines.Where(l => l.Ingredient is not null).ToList();
        return table with
        {
            Columns = [.. table.Columns, new PrintedColumn("Kit")],
            Rows = [.. table.Rows.Select((row, i) => (IReadOnlyList<string>)[.. row, lines[i].KitId is { } id && kits.TryGetValue(id, out var name) ? name : ownKitName])],
            Total = table.Total is { } total ? [.. total, ""] : null,
        };
    }

    /// <summary>The kits were read again: their names and order may have changed.</summary>
    internal void KitsLoaded() => _totals.Invalidate();

    private IReadOnlyList<KitTotal> Totals()
    {
        var lines = _lines.Where(l => l.Ingredient is not null).ToList();
        var batch = lines.Sum(l => l.Grams ?? 0m);
        return
        [
            .. BatchRules.KitsOf(lines, l => l.KitId, _kits).Select(g =>
            {
                var grams = g.Lines.Sum(l => l.Grams ?? 0m);
                return new KitTotal(g.Kit, g.Lines.Count, grams, batch > 0m ? grams / batch * 100m : 0m);
            }),
        ];
    }
}

/// <summary>One row of the Kits table: the kit (null for the batch's own), its lines, their grams and share of the batch.</summary>
public sealed record KitTotal(Kit? Kit, int LineCount, decimal Grams, decimal Percent);
