using System.Collections.ObjectModel;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// The folder the Products list is in, as a file explorer is in one (through ProductsList.CurrentFolder; the path line
/// under the list's toolbar shows it): where New Product, New Composite Product and New Folder put what they make. It
/// follows the row picked first, whoever picked it: a folder is itself, a product the folder it's in, and the list's empty
/// space the top. With no row picked (a search hid it, a new row given up) it stays where it was, but for a new product
/// started on the form showing, which takes the list to its own. It starts at the top.
/// </summary>
public sealed class CurrentFolder
{
    private readonly ProductTree _tree;
    private readonly ObservableCollection<object> _picked;
    private readonly Func<NewProductPlace?> _startedIn;
    private readonly Action _changed;
    private bool _isRefreshing;

    /// <param name="tree">The list's rows.</param>
    /// <param name="picked">The rows picked, whose first it follows (RecordList.SelectedTreeNodes).</param>
    /// <param name="startedIn">Where the new product on the form showing goes, once something is typed in it; null for any other form.</param>
    /// <param name="changed">What follows a change of it, or of what it's called.</param>
    public CurrentFolder(ProductTree tree, ObservableCollection<object> picked, Func<NewProductPlace?> startedIn, Action changed)
    {
        _tree = tree;
        _picked = picked;
        _startedIn = startedIn;
        _changed = changed;
        picked.CollectionChanged += (_, _) =>
        {
            if (!_isRefreshing)
            {
                Follow();
            }
        };
    }

    /// <summary>The user's folder it is; null for the top of the list, and for the Deleted folder.</summary>
    public int? FolderId { get; private set; }

    /// <summary>It's the Deleted folder, or a deleted product is picked: nothing new is put there.</summary>
    public bool IsDeleted { get; private set; }

    /// <summary>The folders down to it, the top of the list first: what the path line shows.</summary>
    public IReadOnlyList<ProductFolderNode> Path
    {
        get
        {
            if (IsDeleted)
            {
                return [_tree.Top, _tree.DeletedFolder];
            }

            List<ProductFolderNode> path = [];
            for (var at = FolderId is { } id ? _tree.Folder(id) : null; at is { IsTop: false }; at = at.ParentFolder)
            {
                path.Insert(0, at);
            }

            return [_tree.Top, .. path];
        }
    }

    /// <summary>
    /// Runs the list's <paramref name="refresh"/>, in which rows are dropped from the ones picked and picked again, and only
    /// then follows the row left picked: one picked on the way is no place the user went.
    /// </summary>
    public void WhileRefreshing(Action refresh)
    {
        _isRefreshing = true;
        try
        {
            refresh();
        }
        finally
        {
            _isRefreshing = false;
        }

        Follow();
    }

    /// <summary>Goes where the row picked is, or with none, the new product the form showing holds.</summary>
    public void Follow()
    {
        (FolderId, IsDeleted) = (_picked.Count > 0 ? _picked[0] : null) switch
        {
            ProductFolderNode { IsDeletedFolder: true } or ProductLeafNode { IsDeleted: true } => (null, true),
            ProductFolderNode { IsTop: true } => (null, false),
            ProductFolderNode { IsNewFolder: true } folder => (folder.ParentFolderId, false),
            ProductFolderNode folder => (folder.FolderId, false),
            ProductLeafNode leaf => (leaf.Product.FolderId, false),
            _ => _startedIn() is { } place ? (place.FolderId, false) : (FolderId, IsDeleted),
        };

        // A folder deleted since, here or on another PC, is no place to put anything.
        if (FolderId is { } id && _tree.Folder(id) is null)
        {
            FolderId = null;
        }

        _changed();
    }
}
