using System.Collections.ObjectModel;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;

namespace TinapayanSMS.Presentation.Trees;

/// <summary>A row of a record list's tree: a folder, or a record in one.</summary>
public abstract class RecordTreeNode : ListTreeNode
{
    /// <summary>What the tree keys the row by: "folder-Breads", "record-12".</summary>
    public abstract string NodeKey { get; }
}

/// <summary>A folder of a record list (a category, a kind of customer, a day), open to start with.</summary>
public sealed class RecordFolderNode : RecordTreeNode, ITreeFolder<RecordTreeNode>
{
    internal RecordFolderNode(string key, string title)
    {
        Key = key;
        _title = title;
        Children.CollectionChanged += (_, _) => RaisePropertyChanged(nameof(Icon));
    }

    public string Key { get; }

    public override string NodeKey => "folder-" + Key;

    private string _title;

    public override string Title => _title;

    internal void Retitle(string title)
    {
        if (_title != title)
        {
            _title = title;
            RaisePropertyChanged(nameof(Title));
        }
    }

    private int _count;

    public override int Count => _count;

    public override AppIcon? Icon => IsExpanded && Children.Count > 0 ? AppIcon.FolderOpen : AppIcon.Folder;

    public override bool IsFolder => true;

    public ObservableCollection<RecordTreeNode> Children { get; } = [];

    private bool _isExpanded = true;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            RaiseAndSetIfChanged(ref _isExpanded, value);
            RaisePropertyChanged(nameof(Icon));
        }
    }

    void ITreeFolder<RecordTreeNode>.ShowCount(int count) => RaiseAndSetIfChanged(ref _count, count, nameof(Count));

    void ITreeFolder<RecordTreeNode>.AnnounceExpanded() => RaisePropertyChanged(nameof(IsExpanded));
}

/// <summary>A record in its folder: its title, and a note after it in a lighter type.</summary>
public sealed class RecordLeafNode<TRecord> : RecordTreeNode
    where TRecord : class
{
    private readonly Func<TRecord, int> _idOf;
    private readonly Func<TRecord, string> _titleOf;
    private readonly Func<TRecord, string?> _noteOf;
    private TRecord _record;

    internal RecordLeafNode(TRecord record, Func<TRecord, int> idOf, Func<TRecord, string> titleOf, Func<TRecord, string?> noteOf)
    {
        _record = record;
        _idOf = idOf;
        _titleOf = titleOf;
        _noteOf = noteOf;
    }

    /// <summary>The record the row stands for, its fresh copy after a load.</summary>
    public TRecord Record
    {
        get => _record;
        internal set
        {
            if (RaiseAndSetIfChanged(ref _record, value))
            {
                RaisePropertyChanged(nameof(Title));
                RaisePropertyChanged(nameof(Note));
            }
        }
    }

    public int Id => _idOf(Record);

    public override string NodeKey => "record-" + Id;

    public override string Title => _titleOf(Record);

    public string? Note => _noteOf(Record);

    public override AppIcon? Icon => null;

    public override bool IsFolder => false;
}

/// <summary>
/// A record list as a tree: a folder for each key the records shown are filed under, in the order they first come, each
/// holding its records in the order given. Every folder starts open. A load merges rather than rebuilds, so the rows keep
/// their objects, which the tree's selection and open folders are tied to (TreeRows), as TinapayanBMS's Orders list does.
/// </summary>
public sealed class RecordTree<TRecord>
    where TRecord : class
{
    private readonly TreeLeaves<TRecord, RecordLeafNode<TRecord>> _leaves;
    private readonly Dictionary<string, RecordFolderNode> _folders = new(StringComparer.Ordinal);

    public RecordTree(Func<TRecord, int> idOf, Func<TRecord, string> titleOf, Func<TRecord, string?> noteOf)
    {
        _leaves = new(idOf, record => new RecordLeafNode<TRecord>(record, idOf, titleOf, noteOf), (leaf, record) => leaf.Record = record);
    }

    public ObservableCollection<RecordFolderNode> Roots { get; } = [];

    public RecordLeafNode<TRecord>? Find(int id) => _leaves.Find(id);

    public void ExpandAll()
    {
        foreach (var folder in _folders.Values)
        {
            folder.IsExpanded = true;
        }
    }

    public void CollapseAll()
    {
        foreach (var folder in _folders.Values)
        {
            folder.IsExpanded = false;
        }
    }

    /// <summary>
    /// Brings the tree in line with <paramref name="shown"/>, the records the list shows in their order, each filed under
    /// <paramref name="folderOf"/>'s key, whose folder is titled <paramref name="folderTitle"/>.
    /// </summary>
    public void Refresh(IReadOnlyList<TRecord> shown, Func<TRecord, string> folderOf, Func<string, string> folderTitle, bool isFiltered)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(folderOf);
        ArgumentNullException.ThrowIfNull(folderTitle);
        var keys = shown.Select(folderOf).Distinct(StringComparer.Ordinal).ToList();
        _leaves.Merge(shown);
        foreach (var key in keys)
        {
            if (_folders.TryGetValue(key, out var folder))
            {
                folder.Retitle(folderTitle(key));
            }
            else
            {
                _folders[key] = new RecordFolderNode(key, folderTitle(key));
            }
        }

        foreach (var gone in _folders.Keys.Where(k => !keys.Contains(k, StringComparer.Ordinal)).ToList())
        {
            _folders.Remove(gone);
        }

        var byFolder = shown.ToLookup(folderOf, StringComparer.Ordinal);
        List<(RecordFolderNode Folder, List<RecordTreeNode> Rows)> wanted =
            [.. keys.Select(k => (_folders[k], (List<RecordTreeNode>)[.. _leaves.RowsOf(byFolder[k])]))];
        TreeRows.RemoveLeaving(Roots, wanted, isFiltered);
        TreeRows.LayFolders(Roots, wanted, isFiltered);
    }
}
