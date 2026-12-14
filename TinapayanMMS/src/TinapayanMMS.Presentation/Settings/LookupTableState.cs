using System.Collections.ObjectModel;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Settings;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// One of Settings' tables typed straight into (units, categories, locations): every row's changes kept until Save writes
/// them in one go, or Discard puts them back. Another PC's save shows at once in the rows with nothing typed in
/// them; a row being typed into keeps what's typed (docs/adr/0012). TinapayanRMS's, without the reordering.
/// </summary>
public abstract class LookupTableState<TRow, TItem> : ScreenState, ISettingsForm
    where TRow : LookupTableRow<TItem>
    where TItem : class
{
    private readonly List<TRow> _removed = [];

    protected LookupTableState(ILookupTableEditor<TItem> editor, ILogger logger)
        : base(logger)
    {
        Editor = editor;
        NewRow = () => CreateRow();

        // Runs each time the tab shows and on each change elsewhere: rows with unsaved changes keep them.
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(async () => Merge(await Editor.GetAllAsync(CancellationToken.None))));
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => HasUnsavedChanges);
        RemoveCommand = ScreenCommand.Of(() => Remove(SelectedRow!), () => SelectedRow is { } row && CanRemove(row));
        // Put back as last read before they're read again, so a read that fails doesn't leave the changes there to be saved after all.
        DiscardCommand = new ScreenCommand(
            () => RunSafelyAsync(async () =>
            {
                ShowStored([.. Rows.Concat(_removed).Where(row => !row.IsNew).Select(row => row.Stored!)]);
                ShowStored(await Editor.GetAllAsync(CancellationToken.None));
            }),
            () => HasUnsavedChanges);
    }

    public ObservableCollection<TRow> Rows { get; } = [];

    /// <summary>Makes the row the table's add row types into.</summary>
    public Func<TRow> NewRow { get; }

    private TRow? _selectedRow;

    public TRow? SelectedRow
    {
        get => _selectedRow;
        set => RaiseAndSetIfChanged(ref _selectedRow, value);
    }

    public bool HasUnsavedChanges => _removed.Count > 0 || Rows.Any(row => row.IsChanged);

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand RemoveCommand { get; }

    public ScreenCommand DiscardCommand { get; }

    protected ILookupTableEditor<TItem> Editor { get; }

    protected abstract TRow CreateRow();

    /// <summary>What Save asks before deleting the rows removed, by their names quoted.</summary>
    protected abstract string DeleteQuestion(IReadOnlyList<string> names);

    protected abstract string SavedText { get; }

    protected virtual bool CanRemove(TRow row) => true;

    protected static string Listed(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";

    private async Task SaveAsync()
    {
        var changes = Changes();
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

    private void ShowStored(IReadOnlyList<TItem> stored)
    {
        var pickedId = SelectedRow?.Id;
        Rows.Clear();
        _removed.Clear();
        Merge(stored);
        SelectedRow = pickedId is > 0 ? Rows.FirstOrDefault(row => row.Id == pickedId) : null;
    }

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
            var ordered = Rows.OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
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
