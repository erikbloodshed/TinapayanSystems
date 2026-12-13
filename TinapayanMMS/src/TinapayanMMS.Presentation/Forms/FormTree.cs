using System.Collections.ObjectModel;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;

namespace TinapayanMMS.Presentation.Forms;

/// <summary>
/// A numbered form as a list of forms shows it (receipts, and the forms after them): its title (its number, or "Draft"),
/// a caption (its date and who), the folder it's filed in (by its step) and where it sorts within it.
/// </summary>
public sealed record FormListEntry(int Id, string Title, string Caption, string Folder, string SortKey, DateTime? UpdatedAt, bool IsDraft);

/// <summary>A row of a list of forms: a folder for a step (Drafts, Posted), or a form in one.</summary>
public abstract class FormTreeNode : ListTreeNode;

/// <summary>A folder of a list of forms, for one step; the forms in <see cref="Children"/>.</summary>
public sealed class FormFolderNode(string title) : FormTreeNode, ITreeFolder<FormTreeNode>
{
    public override string Title { get; } = title;

    public string Key => Title;

    private int _count;

    public override int Count => _count;

    public override AppIcon? Icon => IsExpanded && Children.Count > 0 ? AppIcon.FolderOpen : AppIcon.Folder;

    public override bool IsFolder => true;

    public ObservableCollection<FormTreeNode> Children { get; } = [];

    private bool _isExpanded;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            RaiseAndSetIfChanged(ref _isExpanded, value);
            RaisePropertyChanged(nameof(Icon));
        }
    }

    void ITreeFolder<FormTreeNode>.ShowCount(int count) => RaiseAndSetIfChanged(ref _count, count, nameof(Count));

    void ITreeFolder<FormTreeNode>.AnnounceExpanded() => RaisePropertyChanged(nameof(IsExpanded));
}

/// <summary>A form in its folder, kept while it's listed, so a fresh copy updates it rather than replacing it.</summary>
public sealed class FormLeafNode(FormListEntry entry) : FormTreeNode
{
    private FormListEntry _entry = entry;

    public FormListEntry Entry
    {
        get => _entry;
        internal set
        {
            if (_entry != value)
            {
                _entry = value;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(Title));
            }
        }
    }

    public override string Title => Entry.Title;

    public override AppIcon? Icon => null;

    public override bool IsFolder => false;

    /// <summary>The row of a new form, not saved yet: it has no menu and loads nothing.</summary>
    public bool IsNew => Entry.Id == 0;
}

/// <summary>
/// A list of forms as a tree: a folder for each step, in the order given, each holding its forms by their sort key (the
/// newest first). Refresh merges rather than rebuilds, as the Items list's does, and an empty folder shows only when it's
/// one of the steps that always show.
/// </summary>
public sealed class FormTree(IReadOnlyList<string> folders, IReadOnlySet<string>? alwaysShown = null)
{
    private readonly TreeLeaves<FormListEntry, FormLeafNode> _leaves = new(e => e.Id, e => new FormLeafNode(e), (leaf, e) => leaf.Entry = e);
    private readonly Dictionary<string, FormFolderNode> _folders = folders.ToDictionary(f => f, f => new FormFolderNode(f) { IsExpanded = true });

    public ObservableCollection<FormTreeNode> Roots { get; } = [];

    public FormLeafNode? PendingForm { get; private set; }

    public FormLeafNode? Find(int id) => _leaves.Find(id);

    public FormFolderNode Folder(string title) => _folders[title];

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

    /// <summary>A row for the new form a tab starts, first in <paramref name="folder"/>, until it's saved or its tab leaves it.</summary>
    public FormLeafNode BeginNewForm(string title, string folder)
    {
        EndNewForm();
        var row = PendingForm = new FormLeafNode(new FormListEntry(0, title, "Not saved yet", folder, string.Empty, null, IsDraft: true));
        _folders[folder].Children.Insert(0, row);
        _folders[folder].IsExpanded = true;
        return row;
    }

    public void EndNewForm()
    {
        if (PendingForm is { } row)
        {
            PendingForm = null;
            foreach (var folder in _folders.Values)
            {
                folder.Children.Remove(row);
            }
        }
    }

    public void Refresh(IReadOnlyList<FormListEntry> entries, bool isFiltered)
    {
        _leaves.Merge(entries);
        var byFolder = entries.ToLookup(e => e.Folder);
        var wanted = folders
            .Select(f =>
            {
                List<FormTreeNode> rows = [.. _leaves.RowsOf(byFolder[f].OrderByDescending(e => e.SortKey, StringComparer.Ordinal))];
                if (PendingForm is { } pending && pending.Entry.Folder == f)
                {
                    rows.Insert(0, pending);
                }

                return (Folder: _folders[f], Rows: rows);
            })
            .Where(w => w.Rows.Count > 0 || (alwaysShown?.Contains(w.Folder.Title) ?? false))
            .ToList();
        TreeRows.RemoveLeaving(Roots, wanted, isFiltered);
        TreeRows.LayFolders(Roots, wanted, isFiltered);

        // A new form isn't one yet: its folder counts the saved ones.
        if (PendingForm is { } counted && _folders[counted.Entry.Folder] is ITreeFolder<FormTreeNode> into)
        {
            into.ShowCount(_folders[counted.Entry.Folder].Count - 1);
        }
    }
}
