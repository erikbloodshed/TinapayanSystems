using System.Collections.ObjectModel;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.UseCases.Products;
using TinapayanRMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Product Categories tab: what the Products list groups products under, a list of its own
/// apart from raw material categories (RawMaterialCategoriesState). A table typed straight into, a row per category, and
/// an add row under them; Remove takes the row picked out, and one Save writes every row added, changed or removed, as one
/// transaction (IProductCategoryEditor.SaveAsync), asking first when any is removed.
/// A category can set the Wastage % its products are priced with in place of the shop-wide one, and the costing
/// percentages its new products start with and Apply Costing Defaults gives them, and the Warn Below % its products
/// are flagged with, each in place of Settings'.
/// </summary>
public sealed class ProductCategoriesState : ScreenState
{
    private readonly IProductCategoryEditor _editor;
    private readonly ICostingDefaultsEditor _costingDefaults;

    /// <summary>The stored rows Remove took out, deleted by the next Save.</summary>
    private readonly List<ProductCategoryRow> _removed = [];

    public ProductCategoriesState(IProductCategoryEditor editor, ICostingDefaultsEditor costingDefaults, ILogger logger)
        : base(logger)
    {
        _editor = editor;
        _costingDefaults = costingDefaults;

        // Runs each time the tab shows. Rows with unsaved changes keep them; the others show the categories as stored.
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(async () =>
        {
            Defaults = await _costingDefaults.GetAsync(CancellationToken.None);
            Merge(await _editor.GetAllAsync(CancellationToken.None));
        }));

        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => HasUnsavedChanges);

        RemoveCommand = ScreenCommand.Of(() => Remove(SelectedRow!), () => SelectedRow is not null);

        DiscardCommand = new ScreenCommand(
            () => RunSafelyAsync(async () => ShowStored(await _editor.GetAllAsync(CancellationToken.None))),
            () => HasUnsavedChanges);
    }

    /// <summary>The categories: in name order as read, then the ones added since, in the order they were.</summary>
    public ObservableCollection<ProductCategoryRow> Rows { get; } = [];

    /// <summary>The table's add row's item.</summary>
    public Func<ProductCategoryRow> NewRow { get; } = () => new ProductCategoryRow();

    private ProductCategoryRow? _selectedRow;
    /// <summary>The row picked out in the table, the one Remove takes.</summary>
    public ProductCategoryRow? SelectedRow
    {
        get => _selectedRow;
        set => RaiseAndSetIfChanged(ref _selectedRow, value);
    }

    private CostingDefaults? _defaults;
    /// <summary>
    /// Costing Defaults as last read: what a blank percentage stands for (the shop-wide Wastage %, and Costing Defaults'
    /// costing percentages and Warn Below %), shown greyed in its cell; null until the first load.
    /// </summary>
    public CostingDefaults? Defaults
    {
        get => _defaults;
        private set => RaiseAndSetIfChanged(ref _defaults, value);
    }

    /// <summary>Whether a row was added, changed or removed since the last Save.</summary>
    public bool HasUnsavedChanges => _removed.Count > 0 || Rows.Any(row => row.IsChanged);

    public ScreenCommand LoadCommand { get; }

    /// <summary>Writes every row added, changed or removed, at once.</summary>
    public ScreenCommand SaveCommand { get; }

    /// <summary>Takes the row picked out of the table; a stored one is deleted by the next Save.</summary>
    public ScreenCommand RemoveCommand { get; }

    /// <summary>Puts the table back to the categories as stored, dropping what wasn't saved.</summary>
    public ScreenCommand DiscardCommand { get; }

    private async Task SaveAsync()
    {
        // Checked before anything is asked, and refused with why.
        var changes = Changes();
        _editor.EnsureValid(changes);

        if (_removed.Count > 0 && !await ConfirmDelete.Handle(DeleteQuestion()))
        {
            return;
        }

        await _editor.SaveAsync(changes, CancellationToken.None);
        ShowStored(await _editor.GetAllAsync(CancellationToken.None));
        SuccessMessage = "Product categories saved.";
    }

    private ProductCategoryChanges Changes() => new(
        [.. Rows.Where(row => row.IsNew && row.IsChanged).Select(row => row.ToCategory())],
        [.. Rows.Where(row => !row.IsNew && row.IsChanged).Select(row => row.ToCategory())],
        [.. _removed.Select(row => row.Id)]);

    private string DeleteQuestion()
    {
        var names = _removed.Select(row => $"'{row.Name.Trim()}'").ToList();
        return names.Count == 1
            ? $"Delete the {names[0]} category? Its products are left uncategorized. This can't be undone."
            : $"Delete the {string.Join(", ", names[..^1])} and {names[^1]} categories? Their products are left uncategorized. This can't be undone.";
    }

    private void Remove(ProductCategoryRow row)
    {
        Rows.Remove(row);
        if (!row.IsNew)
        {
            _removed.Add(row);
        }

        SelectedRow = null;
    }

    /// <summary>The table as <paramref name="stored"/> has it, nothing unsaved, the row picked out kept by its id.</summary>
    private void ShowStored(IReadOnlyList<ProductCategory> stored)
    {
        var pickedId = SelectedRow?.Id;
        Rows.Clear();
        _removed.Clear();
        Merge(stored);
        SelectedRow = pickedId is > 0 ? Rows.FirstOrDefault(row => row.Id == pickedId) : null;
    }

    /// <summary>
    /// Brings the table up to <paramref name="stored"/>, leaving every row with unsaved changes as it is: a row as stored
    /// shows its category as now stored, or goes when it's gone; a category new to the table (added from a Products form's
    /// picker) joins it, unless Remove took it out. With nothing unsaved, the rows go into name order.
    /// </summary>
    private void Merge(IReadOnlyList<ProductCategory> stored)
    {
        var byId = stored.ToDictionary(category => category.Id);
        _removed.RemoveAll(row => !byId.ContainsKey(row.Id));

        foreach (var row in Rows.ToList())
        {
            if (row.IsNew || row.IsChanged)
            {
                continue;
            }

            if (byId.TryGetValue(row.Id, out var category))
            {
                row.Load(category);
            }
            else
            {
                Rows.Remove(row);
            }
        }

        var shown = Rows.Concat(_removed).Where(row => !row.IsNew).Select(row => row.Id).ToHashSet();
        foreach (var category in stored.Where(category => !shown.Contains(category.Id)))
        {
            Rows.Add(new ProductCategoryRow(category));
        }

        if (!HasUnsavedChanges)
        {
            var ordered = Rows.Where(row => !row.IsNew).OrderBy(row => row.Name, StringComparer.CurrentCulture).ToList();
            if (!ordered.SequenceEqual(Rows))
            {
                Rows.Clear();
                foreach (var row in ordered)
                {
                    Rows.Add(row);
                }
            }
        }

        if (SelectedRow is { } picked && !Rows.Contains(picked))
        {
            SelectedRow = null;
        }
    }
}
