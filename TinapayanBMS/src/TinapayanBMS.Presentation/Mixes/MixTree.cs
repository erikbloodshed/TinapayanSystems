using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Rms;

namespace TinapayanBMS.Presentation.Mixes;

/// <summary>A row of the Mixes list's tree (MixTree): a role's folder, or a mix in one.</summary>
public abstract class MixTreeNode : ListTreeNode;

/// <summary>
/// A role's folder in the Mixes list, holding TinapayanRMS's mixes in that role, as RMS's Sub-Assemblies list files its
/// sub-assemblies (SubAssemblyFolderNode). Its rows are in <see cref="Children"/>, which the tree (FolderTree) draws under it.
/// </summary>
public sealed class MixFolderNode : MixTreeNode, ITreeFolder<MixTreeNode>
{
    internal MixFolderNode(int roleId, string title)
    {
        RoleId = roleId;
        _title = title;
        Children.CollectionChanged += (_, _) => RaisePropertyChanged(nameof(Icon));
    }

    /// <summary>RMS's id for the role.</summary>
    public int RoleId { get; }

    /// <summary>What names the folder from one run to the next, for remembering whether it was left closed: the role's id, "12".</summary>
    public string Key => RoleId.ToString(CultureInfo.InvariantCulture);

    private int _count;

    /// <summary>The mixes it shows, or while a search filters the list, the matches.</summary>
    public override int Count => _count;

    private string _title;

    public override string Title => _title;

    /// <summary>A role renamed in RMS keeps its folder, under its new name.</summary>
    internal void Rename(string title) => RaiseAndSetIfChanged(ref _title, title, nameof(Title));

    /// <summary>FolderOpen while the folder is open on its rows, and Folder otherwise.</summary>
    public override AppIcon? Icon => IsExpanded && Children.Count > 0 ? AppIcon.FolderOpen : AppIcon.Folder;

    public override bool IsFolder => true;

    public ObservableCollection<MixTreeNode> Children { get; } = [];

    private bool _isExpanded;

    /// <summary>The folder is open. The tree reads and writes it, and it's kept here, so a folder stays as it was left through a load.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            RaiseAndSetIfChanged(ref _isExpanded, value);
            RaisePropertyChanged(nameof(Icon));
        }
    }

    void ITreeFolder<MixTreeNode>.ShowCount(int count) => RaiseAndSetIfChanged(ref _count, count, nameof(Count));

    void ITreeFolder<MixTreeNode>.AnnounceExpanded() => RaisePropertyChanged(nameof(IsExpanded));
}

/// <summary>
/// A mix in its role's folder. There's one for each mix, kept while it's listed, so a fresh copy of it after a load (a
/// sync) updates it rather than replacing it, and the tree's selection stays on it.
/// </summary>
public sealed class MixLeafNode(RmsMix mix) : MixTreeNode
{
    private RmsMix _mix = mix;

    /// <summary>The mix, as the copy of RMS's recipes has it.</summary>
    public RmsMix Mix
    {
        get => _mix;
        internal set
        {
            if (RaiseAndSetIfChanged(ref _mix, value))
            {
                RaisePropertyChanged(nameof(Title));
                RaisePropertyChanged(nameof(BatchText));
            }
        }
    }

    public override string Title => Mix.Name;

    public override AppIcon? Icon => null;

    public override bool IsFolder => false;

    /// <summary>"1,740 g", the batch's weight, shown after the name.</summary>
    public string BatchText => string.Create(CultureInfo.CurrentCulture, $"{Mix.BatchWeight:#,0.#} g");
}

/// <summary>
/// The Mixes list as a tree: a folder for every role a mix is in, in RMS's order of the roles, each holding its mixes by
/// name. A load merges rather than rebuilds, so every folder and mix keeps its node, which the tree's selection and open
/// folders are tied to. As TinapayanRMS's SubAssemblyTree, with nothing named, moved or added here: the mixes are RMS's.
/// </summary>
public sealed class MixTree : IDisposable
{
    private readonly TreeLeaves<RmsMix, MixLeafNode> _leaves = new(m => m.Id, m => new MixLeafNode(m), (leaf, m) => leaf.Mix = m);

    /// <summary>Every role's folder, shown or not, by role id.</summary>
    private readonly Dictionary<int, MixFolderNode> _folders = [];

    /// <summary>Which folders start open, and every one opened or closed since.</summary>
    private readonly FolderMemory _memory;

    /// <param name="memory">The folders left closed last time (<see cref="ClosedFolderKeys"/>); null for none, so every mix shows.</param>
    public MixTree(FolderMemory? memory = null)
    {
        _memory = memory ?? new FolderMemory();
    }

    /// <summary>The role folders the list shows: all of them, or while a search filters it, those holding a match.</summary>
    public ObservableCollection<MixFolderNode> Roots { get; } = [];

    /// <summary>A folder opened or closed, by a click, a search or Expand All: for remembering them.</summary>
    public IObservable<Unit> ExpansionChanged => _memory.ExpansionChanged;

    /// <summary>The mix's row, or null while it isn't listed (a search hides it, or it isn't loaded).</summary>
    public MixLeafNode? Find(int mixId) => _leaves.Find(mixId);

    /// <summary>Every folder closed now, by its key: what to start with next time. Before the first load, the ones it was given.</summary>
    public IReadOnlyList<string> ClosedFolderKeys() => _memory.ClosedKeys(_folders.Values, _folders.Count > 0);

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
    /// Brings the tree in line with <paramref name="shown"/>, the mixes the list shows, in RMS's order (by role, then
    /// name), their roles taken from <paramref name="all"/>. While a search filters the list (<paramref name="isFiltered"/>),
    /// only the folders holding a match show, open.
    /// </summary>
    public void Refresh(IReadOnlyList<RmsMix> all, IReadOnlyList<RmsMix> shown, bool isFiltered)
    {
        var roles = all
            .DistinctBy(m => m.RoleId)
            .OrderBy(m => m.RoleSortOrder)
            .ThenBy(m => m.Role, StringComparer.CurrentCulture)
            .Select(m => (m.RoleId, m.Role))
            .ToList();
        var roleIds = roles.Select(r => r.RoleId).ToHashSet();
        _leaves.Merge(shown);
        foreach (var (roleId, name) in roles)
        {
            if (_folders.TryGetValue(roleId, out var folder))
            {
                folder.Rename(name);
            }
            else
            {
                _folders[roleId] = _memory.Track(new MixFolderNode(roleId, name));
            }
        }

        // A role no mix is in any more loses its folder.
        foreach (var id in _folders.Keys.Where(id => !roleIds.Contains(id)).ToList())
        {
            _folders.Remove(id);
        }

        var byRole = shown.ToLookup(m => m.RoleId);
        List<(MixFolderNode Folder, List<MixTreeNode> Rows)> wanted =
            [.. roles.Select(role => (_folders[role.RoleId], (List<MixTreeNode>)[.. _leaves.RowsOf(byRole[role.RoleId])]))];
        TreeRows.RemoveLeaving(Roots, wanted, isFiltered);
        TreeRows.LayFolders(Roots, wanted, isFiltered);
    }

    public void Dispose() => _memory.Dispose();
}
