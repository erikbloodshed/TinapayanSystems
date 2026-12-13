using System.Collections.ObjectModel;
using System.Reactive;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Presentation.Products;

/// <summary>A product on the Products list: TinapayanRMS's product, and the rule TinapayanBMS keeps for it, if any.</summary>
public sealed record ProductRow(RmsProduct Product, ProductRule? Rule)
{
    public int Id => Product.Id;

    public string Name => Product.Name;

    /// <summary>Its category in RMS, or "No category".</summary>
    public string Category => string.IsNullOrWhiteSpace(Product.Category) ? ProductTree.NoCategory : Product.Category;
}

/// <summary>A row of the Products list's tree: a category's folder, or a product in one.</summary>
public abstract class ProductTreeNode : ListTreeNode;

/// <summary>A category's folder in the Products list, as the Mixes list files its mixes by role.</summary>
public sealed class ProductFolderNode : ProductTreeNode, ITreeFolder<ProductTreeNode>
{
    internal ProductFolderNode(string category)
    {
        Key = category;
        Children.CollectionChanged += (_, _) => RaisePropertyChanged(nameof(Icon));
    }

    /// <summary>The category's name, which also names the folder from one run to the next.</summary>
    public string Key { get; }

    private int _count;

    public override int Count => _count;

    public override string Title => Key;

    public override AppIcon? Icon => IsExpanded && Children.Count > 0 ? AppIcon.FolderOpen : AppIcon.Folder;

    public override bool IsFolder => true;

    public ObservableCollection<ProductTreeNode> Children { get; } = [];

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

    void ITreeFolder<ProductTreeNode>.ShowCount(int count) => RaiseAndSetIfChanged(ref _count, count, nameof(Count));

    void ITreeFolder<ProductTreeNode>.AnnounceExpanded() => RaisePropertyChanged(nameof(IsExpanded));
}

/// <summary>A product in its category's folder, kept while it's listed, so a load updates it rather than replacing it.</summary>
public sealed class ProductLeafNode(ProductRow row) : ProductTreeNode
{
    private ProductRow _row = row;

    public ProductRow Row
    {
        get => _row;
        internal set
        {
            if (RaiseAndSetIfChanged(ref _row, value))
            {
                RaisePropertyChanged(nameof(Title));
                RaisePropertyChanged(nameof(RuleText));
            }
        }
    }

    public override string Title => Row.Name;

    public override AppIcon? Icon => null;

    public override bool IsFolder => false;

    /// <summary>"High-risk" for a product on QA's High-Risk Product List, shown after the name; nothing for any other.</summary>
    public string RuleText => Row.Rule is { IsHighRisk: true } ? "High-risk" : string.Empty;
}

/// <summary>
/// The Products list as a tree: a folder for each of RMS's categories, by name (No category last), each holding its
/// products by name. A load merges rather than rebuilds, as the Mixes list's tree does.
/// </summary>
public sealed class ProductTree : IDisposable
{
    /// <summary>The folder of the products RMS gives no category.</summary>
    public const string NoCategory = "No category";

    private readonly TreeLeaves<ProductRow, ProductLeafNode> _leaves = new(p => p.Id, p => new ProductLeafNode(p), (leaf, p) => leaf.Row = p);
    private readonly Dictionary<string, ProductFolderNode> _folders = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly FolderMemory _memory;

    public ProductTree(FolderMemory? memory = null)
    {
        _memory = memory ?? new FolderMemory();
    }

    public ObservableCollection<ProductFolderNode> Roots { get; } = [];

    public IObservable<Unit> ExpansionChanged => _memory.ExpansionChanged;

    public ProductLeafNode? Find(int productId) => _leaves.Find(productId);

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

    /// <summary>Brings the tree in line with <paramref name="shown"/>, its categories taken from <paramref name="all"/>.</summary>
    public void Refresh(IReadOnlyList<ProductRow> all, IReadOnlyList<ProductRow> shown, bool isFiltered)
    {
        var categories = all
            .Select(p => p.Category)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(c => c == NoCategory)
            .ThenBy(c => c, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        _leaves.Merge(shown);
        foreach (var category in categories.Where(c => !_folders.ContainsKey(c)))
        {
            _folders[category] = _memory.Track(new ProductFolderNode(category));
        }

        foreach (var gone in _folders.Keys.Where(k => !categories.Contains(k, StringComparer.CurrentCultureIgnoreCase)).ToList())
        {
            _folders.Remove(gone);
        }

        var byCategory = shown.ToLookup(p => p.Category, StringComparer.CurrentCultureIgnoreCase);
        List<(ProductFolderNode Folder, List<ProductTreeNode> Rows)> wanted =
            [.. categories.Select(c => (_folders[c], (List<ProductTreeNode>)[.. _leaves.RowsOf(byCategory[c])]))];
        TreeRows.RemoveLeaving(Roots, wanted, isFiltered);
        TreeRows.LayFolders(Roots, wanted, isFiltered);
    }

    public void Dispose() => _memory.Dispose();
}
