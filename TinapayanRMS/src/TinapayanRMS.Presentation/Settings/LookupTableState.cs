using System.Collections.ObjectModel;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// One of Settings' tables typed straight into (product categories): a row per item and an add row under them; Remove
/// takes the row picked out, and one Save writes every row added, changed or removed, as one transaction, asking first
/// when any is removed (<see cref="ILookupTableEditor{TItem}"/>). Discard Changes reads the table back. Each table says
/// what its rows are, what Delete asks, and what Save says it did.
/// </summary>
/// <typeparam name="TRow">The table's row.</typeparam>
/// <typeparam name="TItem">The kind of item the table holds.</typeparam>
public abstract class LookupTableState<TRow, TItem> : ScreenState
    where TRow : LookupTableRow<TItem>
    where TItem : class
{
    /// <summary>The stored rows Remove took out, deleted by the next Save.</summary>
    private readonly List<TRow> _removed = [];

    /// <param name="editor">What reads the list, checks a Save's changes and writes them.</param>
    /// <param name="logger">Where a failure is logged.</param>
    protected LookupTableState(ILookupTableEditor<TItem> editor, ILogger logger)
        : base(logger)
    {
        Editor = editor;
        NewRow = () => CreateRow();

        // Runs each time the tab shows. Rows with unsaved changes keep them; the others show the items as stored.
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(async () =>
        {
            await LoadMoreAsync();
            Merge(await Editor.GetAllAsync(CancellationToken.None));
        }));

        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => HasUnsavedChanges);

        RemoveCommand = ScreenCommand.Of(() => Remove(SelectedRow!), () => SelectedRow is not null);

        DiscardCommand = new ScreenCommand(
            () => RunSafelyAsync(async () => ShowStored(await Editor.GetAllAsync(CancellationToken.None))),
            () => HasUnsavedChanges);
    }

    /// <summary>The items: in name order as read, then the ones added since, in the order they were.</summary>
    public ObservableCollection<TRow> Rows { get; } = [];

    /// <summary>The table's add row's item.</summary>
    public Func<TRow> NewRow { get; }

    private TRow? _selectedRow;
    /// <summary>The row picked out in the table, the one Remove takes.</summary>
    public TRow? SelectedRow
    {
        get => _selectedRow;
        set => RaiseAndSetIfChanged(ref _selectedRow, value);
    }

    /// <summary>Whether a row was added, changed or removed since the last Save.</summary>
    public bool HasUnsavedChanges => _removed.Count > 0 || Rows.Any(row => row.IsChanged);

    public ScreenCommand LoadCommand { get; }

    /// <summary>Writes every row added, changed or removed, at once.</summary>
    public ScreenCommand SaveCommand { get; }

    /// <summary>Takes the row picked out of the table; a stored one is deleted by the next Save.</summary>
    public ScreenCommand RemoveCommand { get; }

    /// <summary>Puts the table back to the items as stored, dropping what wasn't saved.</summary>
    public ScreenCommand DiscardCommand { get; }

    /// <summary>What reads the list, checks a Save's changes and writes them.</summary>
    protected ILookupTableEditor<TItem> Editor { get; }

    /// <summary>A new, empty row.</summary>
    protected abstract TRow CreateRow();

    /// <summary>
    /// What Save asks before deleting the items named <paramref name="names"/> (each quoted, <see cref="Listed"/>): one or
    /// more.
    /// </summary>
    protected abstract string DeleteQuestion(IReadOnlyList<string> names);

    /// <summary>What Save says it did.</summary>
    protected abstract string SavedText { get; }

    /// <summary>What a load reads besides the list, before it: nothing, unless a table says otherwise.</summary>
    protected virtual Task LoadMoreAsync() => Task.CompletedTask;

    /// <summary>"'Cakes'", "'Cakes' and 'Pies'", "'Breads', 'Cakes' and 'Pies'".</summary>
    protected static string Listed(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";

    private async Task SaveAsync()
    {
        // Checked before anything is asked, and refused with why.
        var changes = Changes();
        Editor.EnsureValid(changes);

        if (_removed.Count > 0 && !await ConfirmDelete.Handle(DeleteQuestion([.. _removed.Select(row => $"'{row.Name.Trim()}'")])))
        {
            return;
        }

        await Editor.SaveAsync(changes, CancellationToken.None);
        ShowStored(await Editor.GetAllAsync(CancellationToken.None));
        SuccessMessage = SavedText;
    }

    private LookupTableChanges<TItem> Changes() => new(
        [.. Rows.Where(row => row.IsNew && row.IsChanged).Select(row => row.ToItem())],
        [.. Rows.Where(row => !row.IsNew && row.IsChanged).Select(row => row.ToItem())],
        [.. _removed.Select(row => row.Id)]);

    private TRow RowOf(TItem stored)
    {
        var row = CreateRow();
        row.Load(stored);
        return row;
    }

    private void Remove(TRow row)
    {
        Rows.Remove(row);
        if (!row.IsNew)
        {
            _removed.Add(row);
        }

        SelectedRow = null;
    }

    /// <summary>The table as <paramref name="stored"/> has it, nothing unsaved, the row picked out kept by its id.</summary>
    private void ShowStored(IReadOnlyList<TItem> stored)
    {
        var pickedId = SelectedRow?.Id;
        Rows.Clear();
        _removed.Clear();
        Merge(stored);
        SelectedRow = pickedId is > 0 ? Rows.FirstOrDefault(row => row.Id == pickedId) : null;
    }

    /// <summary>
    /// Brings the table up to <paramref name="stored"/>, leaving every row with unsaved changes as it is: a row as stored
    /// shows its item as now stored, or goes when it's gone; an item new to the table (added from another screen's picker)
    /// joins it, unless Remove took it out. With nothing unsaved, the rows go into name order.
    /// </summary>
    private void Merge(IReadOnlyList<TItem> stored)
    {
        // Each item as a row of its own, whose id is the one the rows are matched by.
        var byId = stored.Select(RowOf).ToDictionary(row => row.Id);
        _removed.RemoveAll(row => !byId.ContainsKey(row.Id));

        foreach (var row in Rows.ToList())
        {
            if (row.IsNew || row.IsChanged)
            {
                continue;
            }

            if (byId.TryGetValue(row.Id, out var fresh))
            {
                row.Load(fresh.Stored!);
            }
            else
            {
                Rows.Remove(row);
            }
        }

        var shown = Rows.Concat(_removed).Where(row => !row.IsNew).Select(row => row.Id).ToHashSet();
        foreach (var row in byId.Values.Where(row => !shown.Contains(row.Id)))
        {
            Rows.Add(row);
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
