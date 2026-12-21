using System.Collections.ObjectModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;

namespace TinapayanMMS.Presentation.Items;

/// <summary>
/// An item's Storage table (docs/adr/0048), inFlow's way: a row a place, with how much of the item is there, typed into as
/// a purchase order's lines are, with empty rows under them. Save sends each place's quantity with what the table showed
/// on hand there, and the server posts the difference as an adjustment.
/// </summary>
public sealed partial class ItemForm
{
    // The places as stock had them when the table was last read from it: what's typed is posted against these.
    private IReadOnlyList<StorageRowSnapshot> _storageRead = [];

    // Whether anything was typed into the table since it was read, undone or not: it isn't read again then, so no undo or
    // redo step holds rows typed over quantities other than those it's posted against. And whether the form itself is
    // writing the rows, which is no typing.
    private bool _storageTyped;
    private bool _writingStorage;

    private StorageRow? _selectedStorageRow;

    public ObservableCollection<StorageRow> Storage { get; } = [];

    /// <summary>The table's empty rows' drafts.</summary>
    public StorageRow NewStorageRow() => WatchedStorage(new StorageRow());

    public StorageRow? SelectedStorageRow { get => _selectedStorageRow; set => RaiseAndSetIfChanged(ref _selectedStorageRow, value); }

    public ScreenCommand RemoveStorageRowCommand { get; }

    /// <summary>
    /// Whether the table takes typing, given the rights to change items and stock: a stocked item (docs/adr/0047), kept in
    /// the standard unit it was read in, its quantities being in that unit.
    /// </summary>
    public bool StorageTakesTyping => InventoryType == InventoryType.Stocked && (_saved is null || StandardUnit?.Id == _saved.StandardUnitId);

    /// <summary>The locations a row can be at: those in use, and the row's own.</summary>
    public IEnumerable<LocationDetail> StorageLocationsFor(StorageRow row) =>
        Choices.Locations.Where(l => l.IsActive || l.Id == row.Location?.Id);

    /// <summary>Whether the table has a Sublocation column (Settings → Stock and Purchasing).</summary>
    public bool ShowsSublocation => Choices.Fields.Sublocation;

    /// <summary>
    /// The sublocation a row is saved at: as typed, or, with no Sublocation column, the shelf it was itself read on while it's
    /// at that location, and else what a delivery there would take (the item's own at its default location, none anywhere
    /// else). Worked out as it's asked for, so a row moved and moved back is on its own shelf, and one typed before the column
    /// went isn't used.
    /// </summary>
    public string StorageSublocationOf(StorageRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return ShowsSublocation ? row.Sublocation.Trim()
            : row.ReadAt is { } place && place.LocationId == row.Location?.Id ? place.Sublocation
            : row.Location is { } at && at.Id == DefaultLocation?.Id ? DefaultSublocation.Trim()
            : string.Empty;
    }

    /// <summary>Whether a row shows nothing picked or typed: a sublocation left in it with no column to show it is nothing.</summary>
    public bool IsBlankStorage(StorageRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.IsBlank || (!ShowsSublocation && row is { Location: null, Quantity: null });
    }

    /// <summary>
    /// Each place on the table and each the table read and no longer has, with what was on hand there when it was read and
    /// what's typed (0 for a place taken off); none when nothing differs from what was read. A row whose quantity is
    /// cleared keeps what's there: a place is emptied by typing 0 or by Remove Line, not by a box left empty.
    /// </summary>
    public IReadOnlyList<StorageChange> StorageChanges()
    {
        var read = _storageRead.GroupBy(r => PlaceKey(r.LocationId, r.Sublocation)).ToDictionary(g => g.Key, g => g.Sum(r => r.Quantity ?? 0m));
        var rows = Storage.Where(r => !IsBlankStorage(r)).Select(r => (LocationId: r.Location?.Id, Sublocation: StorageSublocationOf(r), r.Quantity)).ToList();
        List<StorageChange> changes =
        [
            .. rows.Select(r =>
            {
                var onHand = read.GetValueOrDefault(PlaceKey(r.LocationId, r.Sublocation));
                return new StorageChange(r.LocationId ?? 0, r.Sublocation, onHand, r.Quantity ?? onHand);
            }),
        ];
        var kept = rows.Select(r => PlaceKey(r.LocationId, r.Sublocation)).ToHashSet(StringComparer.Ordinal);
        changes.AddRange(_storageRead
            .Where(r => !kept.Contains(PlaceKey(r.LocationId, r.Sublocation)))
            .Select(r => new StorageChange(r.LocationId ?? 0, r.Sublocation, r.Quantity ?? 0m, 0m)));
        return changes.Exists(c => c.Quantity != c.OnHand || c.LocationId == 0) ? changes : [];
    }

    // The table read again from stock, as the Stock tab is: unless something is typed in it, which stays, to be posted
    // against what it was typed over. The undo steps take the fresh rows, so reading them is no change to save.
    private void ReadStorage(ItemStock stock)
    {
        if (_storageTyped || StorageChanges().Count > 0)
        {
            return;
        }

        var names = Choices.Locations.ToDictionary(l => l.Id, l => l.Name);
        IReadOnlyList<StorageRowSnapshot> read =
        [
            .. stock.Places.Where(p => p.LocationId > 0)
                .GroupBy(p => PlaceKey(p.LocationId, p.Sublocation))
                .Select(g => new StorageRowSnapshot(g.First().LocationId, g.First().Sublocation, g.Sum(p => p.Quantity), new StoragePlace(g.First().LocationId, g.First().Sublocation)))
                .OrderBy(r => names.GetValueOrDefault(r.LocationId ?? 0, string.Empty), StringComparer.CurrentCulture)
                .ThenBy(r => r.Sublocation, StringComparer.CurrentCulture),
        ];
        _storageRead = read;
        ApplyRestore(() => Writing(() => MergeStorage(read)));
        History.RewriteAll(s => s with { Storage = read });
    }

    // Forgets what was read: the item showing is another, or read again from scratch.
    private void ForgetStorage() => (_storageRead, _storageTyped) = ([], false);

    // The rows as an undo step, or a load, has them.
    private void ShowStorage(IReadOnlyList<StorageRowSnapshot> rows) => Writing(() =>
    {
        Storage.Clear();
        foreach (var row in rows)
        {
            Storage.Add(StorageRowOf(row));
        }

        SelectedStorageRow = null;
    });

    // The rows brought in line with a fresh read, each kept where its place still is, so a cell being typed into isn't
    // taken away from under the cursor: a place's quantity changed, the places new to stock added under them, the places
    // stock no longer has taken off.
    private void MergeStorage(IReadOnlyList<StorageRowSnapshot> read)
    {
        var fresh = read.ToDictionary(r => PlaceKey(r.LocationId, r.Sublocation), StringComparer.Ordinal);
        for (var i = Storage.Count - 1; i >= 0; i--)
        {
            if (!fresh.ContainsKey(PlaceKey(Storage[i].Location?.Id, Storage[i].Sublocation)))
            {
                Storage.RemoveAt(i);
            }
        }

        var shown = Storage.ToDictionary(r => PlaceKey(r.Location?.Id, r.Sublocation), StringComparer.Ordinal);
        foreach (var (key, row) in fresh)
        {
            if (shown.TryGetValue(key, out var there))
            {
                there.Quantity = row.Quantity;
            }
            else
            {
                Storage.Add(StorageRowOf(row));
            }
        }
    }

    private StorageRow StorageRowOf(StorageRowSnapshot row) => WatchedStorage(new StorageRow
    {
        Location = Choices.Locations.FirstOrDefault(l => l.Id == row.LocationId),
        Sublocation = row.Sublocation,
        Quantity = row.Quantity,
        ReadAt = row.ReadAt,
    });

    private StorageRow WatchedStorage(StorageRow row)
    {
        row.PropertyChanged += (_, _) =>
        {
            _storageTyped |= !_writingStorage;
            History.RefreshDirty();
        };
        return row;
    }

    // A row typed in, or one taken off (Remove Line, or a row the table adds as it's typed into).
    private void StorageRowsChanged() => _storageTyped |= !_writingStorage;

    private void Writing(Action write)
    {
        var was = _writingStorage;
        _writingStorage = true;
        try
        {
            write();
        }
        finally
        {
            _writingStorage = was;
        }
    }

    // The view's load: each row's location pointed at its fresh copy.
    private void TakeStorageLoad() => Writing(() =>
    {
        foreach (var row in Storage)
        {
            row.Location = row.Location is { } l ? Choices.Locations.FirstOrDefault(x => x.Id == l.Id) : null;
        }
    });

    private static string PlaceKey(int? locationId, string sublocation) =>
        $"{locationId?.ToString(CultureInfo.InvariantCulture)}/{sublocation.Trim().ToUpperInvariant()}";
}
