using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.UseCases.Items;

namespace TinapayanMMS.Presentation.Items;

/// <summary>A row of the Items list: a category's folder, the folder of items with none, or an item in one.</summary>
public abstract class ItemTreeNode : ListTreeNode;

/// <summary>
/// A folder of the Items list: a category's, or No Category's for the items filed in none (<see cref="CategoryId"/> null), or
/// the row New Folder adds while its name is typed into it. Its rows are in <see cref="Children"/>, which the tree
/// (FolderTree) draws under it. TinapayanRMS's RawMaterialFolderNode, one level deep.
/// </summary>
public sealed class ItemFolderNode : ItemTreeNode, ITreeFolder<ItemTreeNode>
{
    public const string NoCategoryTitle = "No Category";

    public const string NewFolderTitle = "New folder";

    private ItemFolderNode(int? categoryId, string title, bool isNewFolder)
    {
        CategoryId = categoryId;
        _title = title;
        IsNewFolder = isNewFolder;
        Children.CollectionChanged += (_, _) => RaisePropertyChanged(nameof(Icon));
    }

    public static ItemFolderNode ForCategory(Choice category) => new(category.Id, category.Name, isNewFolder: false);

    public static ItemFolderNode ForNoCategory() => new(null, NoCategoryTitle, isNewFolder: false);

    public static ItemFolderNode NewFolder() => new(null, NewFolderTitle, isNewFolder: true);

    /// <summary>The category; null for No Category's folder, and for a new folder until its name saves one.</summary>
    public int? CategoryId { get; }

    public bool IsNewFolder { get; }

    /// <summary>No Category's: it can't be renamed or deleted, and holds what's filed in none.</summary>
    public bool IsNoCategory => CategoryId is null && !IsNewFolder;

    /// <summary>What names the folder from one run to the next, for remembering whether it was left closed.</summary>
    public string Key => IsNewFolder ? "New" : CategoryId is { } id ? id.ToString(CultureInfo.InvariantCulture) : "None";

    public IEnumerable<ItemLeafNode> Items => Children.OfType<ItemLeafNode>();

    private int _count;

    public override int Count => _count;

    private string _title;

    public override string Title => _title;

    internal void Rename(string title) => RaiseAndSetIfChanged(ref _title, title, nameof(Title));

    public override AppIcon? Icon => IsExpanded && Children.Count > 0 ? AppIcon.FolderOpen : AppIcon.Folder;

    public override bool IsFolder => true;

    public ObservableCollection<ItemTreeNode> Children { get; } = [];

    private bool _isExpanded;

    /// <summary>The folder is open: the tree reads and writes it, and it's kept through a refresh or a search.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            RaiseAndSetIfChanged(ref _isExpanded, value);
            RaisePropertyChanged(nameof(Icon));
        }
    }

    void ITreeFolder<ItemTreeNode>.ShowCount(int count) => RaiseAndSetIfChanged(ref _count, count, nameof(Count));

    void ITreeFolder<ItemTreeNode>.AnnounceExpanded() => RaisePropertyChanged(nameof(IsExpanded));
}

/// <summary>
/// An item in its folder, kept while the item is listed, so a fresh copy (after a load or a move) updates it rather than
/// replacing it, and an item moved to another folder takes it along.
/// </summary>
public sealed class ItemLeafNode(ItemSummary item) : ItemTreeNode
{
    private ItemSummary _item = item;

    public ItemSummary Item
    {
        get => _item;
        internal set
        {
            if (!Equals(_item, value))
            {
                _item = value;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(Title));
            }
        }
    }

    public override string Title => Item.Name;

    public override AppIcon? Icon => null;

    public override bool IsFolder => false;

    /// <summary>The row New adds while its name is typed into it, and until the item is saved: no menu, no drag, no load.</summary>
    public bool IsNew => Item.Id == 0;
}

/// <summary>
/// The Items list as a tree: a folder for every category, by name, then No Category's, each holding its items by name.
/// Refresh merges rather than rebuilds, so every folder and item keeps its node, which the tree's selection and open folders
/// are tied to. TinapayanRMS's RawMaterialTree, without the type folders.
/// </summary>
public sealed class ItemTree : IDisposable
{
    private readonly TreeLeaves<ItemSummary, ItemLeafNode> _leaves = new(i => i.Id, i => new ItemLeafNode(i), (leaf, i) => leaf.Item = i);
    private readonly Dictionary<int, ItemFolderNode> _categoryFolders = [];
    private readonly FolderMemory _memory;
    private readonly ItemFolderNode _noCategory;
    private bool _isFilled;

    public ItemTree(FolderMemory? memory = null)
    {
        _memory = memory ?? new FolderMemory();
        _noCategory = _memory.Track(ItemFolderNode.ForNoCategory());
    }

    /// <summary>The folders the tree shows at its top, in order.</summary>
    public ObservableCollection<ItemTreeNode> Roots { get; } = [];

    public IObservable<Unit> ExpansionChanged => _memory.ExpansionChanged;

    public ItemFolderNode NoCategory => _noCategory;

    public ItemLeafNode? Find(int itemId) => _leaves.Find(itemId);

    public ItemFolderNode? CategoryFolder(int categoryId) => _categoryFolders.GetValueOrDefault(categoryId);

    public ItemFolderNode? PendingFolder { get; private set; }

    public ItemLeafNode? PendingItem { get; private set; }

    /// <summary>The category a new item started from a row takes: a folder's, or an item's; none for no row.</summary>
    public static int? NewItemCategory(object? row) => row switch
    {
        ItemFolderNode { IsNewFolder: false } folder => folder.CategoryId,
        ItemLeafNode { IsNew: false } leaf => leaf.Item.CategoryId,
        _ => null,
    };

    public IReadOnlyList<string> ClosedFolderKeys() => _memory.ClosedKeys(_categoryFolders.Values.Append(_noCategory), _isFilled);

    public void ExpandAll()
    {
        foreach (var folder in AllFolders())
        {
            folder.IsExpanded = true;
        }
    }

    public void CollapseAll()
    {
        foreach (var folder in AllFolders())
        {
            folder.IsExpanded = false;
        }
    }

    private IEnumerable<ItemFolderNode> AllFolders() => _categoryFolders.Values.Append(_noCategory);

    /// <summary>Adds a "New folder" row last among the folders, for its name to be typed into; one at a time.</summary>
    public ItemFolderNode BeginNewFolder()
    {
        EndNewFolder();
        var folder = PendingFolder = ItemFolderNode.NewFolder();
        Roots.Add(folder);
        return folder;
    }

    public void EndNewFolder()
    {
        if (PendingFolder is { } folder)
        {
            PendingFolder = null;
            Roots.Remove(folder);
        }
    }

    /// <summary>Adds a row for the new item the form starts, last in its category's folder, which opens to show it.</summary>
    public ItemLeafNode BeginNewItem(ItemSummary item)
    {
        EndNewItem();
        var row = PendingItem = new ItemLeafNode(item);
        var folder = FolderOf(item.CategoryId);
        folder.Children.Add(row);
        folder.IsExpanded = true;
        return row;
    }

    public void EndNewItem()
    {
        if (PendingItem is { } row)
        {
            PendingItem = null;
            foreach (var folder in AllFolders())
            {
                folder.Children.Remove(row);
            }
        }
    }

    private ItemFolderNode FolderOf(int? categoryId) => categoryId is { } id && _categoryFolders.TryGetValue(id, out var folder) ? folder : _noCategory;

    public void Dispose() => _memory.Dispose();

    /// <summary>Where dropping <paramref name="item"/> on <paramref name="target"/> files it; null when it's there already.</summary>
    public static ItemMove? MoveTo(ItemTreeNode? target, ItemSummary item)
    {
        if (item.Id == 0)
        {
            return null;
        }

        (bool Ok, int? CategoryId) place = target switch
        {
            ItemFolderNode { IsNewFolder: false } folder => (true, folder.CategoryId),
            ItemLeafNode { IsNew: false } leaf => (true, leaf.Item.CategoryId),
            _ => (false, null),
        };
        return place.Ok && place.CategoryId != item.CategoryId ? new ItemMove(item.Id, place.CategoryId) : null;
    }

    public static IReadOnlyList<ItemMove> MovesTo(ItemTreeNode? target, IEnumerable<ItemSummary> items) => [.. items.Select(i => MoveTo(target, i)).OfType<ItemMove>()];

    /// <summary>Filing each of <paramref name="items"/> under <paramref name="categoryId"/>, leaving out any there already: Move To.</summary>
    public static IReadOnlyList<ItemMove> MovesTo(int? categoryId, IEnumerable<ItemSummary> items) =>
        [.. items.Where(i => i.CategoryId != categoryId).Select(i => new ItemMove(i.Id, categoryId))];

    /// <summary>
    /// Brings the tree in line with <paramref name="categories"/> and <paramref name="items"/> (as the list shows them); while
    /// a search filters the list (<paramref name="isFiltered"/>), only the folders holding a match show, open.
    /// </summary>
    public void Refresh(IReadOnlyList<Choice> categories, IReadOnlyList<ItemSummary> items, bool isFiltered)
    {
        var ordered = categories.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var ids = ordered.Select(c => c.Id).ToHashSet();
        _leaves.Merge(items);
        foreach (var category in ordered)
        {
            if (_categoryFolders.TryGetValue(category.Id, out var folder))
            {
                folder.Rename(category.Name);
            }
            else
            {
                _categoryFolders[category.Id] = _memory.Track(ItemFolderNode.ForCategory(category));
            }
        }

        foreach (var gone in _categoryFolders.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            _categoryFolders.Remove(gone);
        }

        var byCategory = items.ToLookup(i => i.CategoryId is { } id && ids.Contains(id) ? id : (int?)null);
        List<(ItemFolderNode Folder, List<ItemTreeNode> Rows)> wanted =
        [
            .. ordered.Select(c => (_categoryFolders[c.Id], RowsOf(byCategory[c.Id]))),
            (_noCategory, RowsOf(byCategory[null])),
        ];

        // The new item's row stays last in its folder, uncounted; No Category's folder shows only with something in it.
        if (PendingItem is { } pending)
        {
            wanted.First(w => w.Folder == FolderOf(pending.Item.CategoryId)).Rows.Add(pending);
        }

        var shown = wanted.Where(w => w.Folder != _noCategory || w.Rows.Count > 0).ToList();
        if (PendingFolder is { } newFolder)
        {
            shown.Add((newFolder, []));
        }

        TreeRows.RemoveLeaving(Roots, shown, isFiltered);
        TreeRows.LayFolders(Roots, shown, isFiltered);
        if (PendingItem is { } counted && FolderOf(counted.Item.CategoryId) is ITreeFolder<ItemTreeNode> into)
        {
            into.ShowCount(FolderOf(counted.Item.CategoryId).Count - 1);
        }

        _isFilled |= ordered.Count > 0 || items.Count > 0;

        List<ItemTreeNode> RowsOf(IEnumerable<ItemSummary> inFolder) => [.. _leaves.RowsOf(inFolder)];
    }
}
