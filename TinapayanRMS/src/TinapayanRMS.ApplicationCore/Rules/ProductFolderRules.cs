using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// The Products list's folders (ProductFolder): their names, where each sits in the tree of folders, and the order the
/// list shows and prints products in. Every walk up or down the tree stops where a folder comes round again, so a loop
/// left by an edit outside the app can't hang it.
/// </summary>
public static class ProductFolderRules
{
    public const int MaxNameLength = 100;

    /// <summary>What separates the folders of a path: "Breads › Holiday".</summary>
    public const string PathSeparator = " › ";

    /// <summary>What the top of the list is called where a folder's path would be, as a product loose there has none.</summary>
    public const string TopTitle = "Products";

    /// <summary>
    /// A folder's name as it's saved: without spaces at either end, refused when there's nothing else or it's too long.
    /// PostgreSQL's collation counts a space at the end, so "Breads " would get past the unique index beside "Breads".
    /// </summary>
    public static string StoredName(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            throw new BusinessRuleException("Every folder needs a name.");
        }

        return trimmed.Length <= MaxNameLength
            ? trimmed
            : throw new BusinessRuleException($"A folder's name can be at most {MaxNameLength} characters.");
    }

    /// <summary>
    /// The ids of <paramref name="folderId"/> and of every folder inside it, however deep: what moves, prints or is
    /// counted with it.
    /// </summary>
    public static IReadOnlySet<int> SubtreeIds(IEnumerable<ProductFolder> folders, int folderId)
    {
        var children = folders.Where(f => f.ParentId is not null).ToLookup(f => f.ParentId!.Value, f => f.Id);
        HashSet<int> ids = [folderId];
        var pending = new Stack<int>([folderId]);
        while (pending.TryPop(out var id))
        {
            foreach (var child in children[id])
            {
                if (ids.Add(child))
                {
                    pending.Push(child);
                }
            }
        }

        return ids;
    }

    /// <summary>
    /// Whether going up from <paramref name="folderId"/>, parent by parent, comes round to a folder again: a loop of
    /// parents only an edit outside the app can leave, as the database refuses only a folder that's its own parent. The
    /// list shows such a folder at the top (ProductTree), and a printout lists it there (<see cref="InListOrder"/>).
    /// </summary>
    public static bool IsInLoop(IReadOnlyDictionary<int, ProductFolder> byId, int folderId)
    {
        HashSet<int> seen = [];
        for (int? at = folderId; at is { } current && byId.TryGetValue(current, out var folder); at = folder.ParentId)
        {
            if (!seen.Add(current))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="folderId"/> is <paramref name="ancestorId"/> or inside it, however deep.</summary>
    public static bool IsInside(IEnumerable<ProductFolder> folders, int folderId, int ancestorId)
    {
        var byId = folders.ToDictionary(f => f.Id);
        HashSet<int> seen = [];
        for (int? id = folderId; id is { } current && seen.Add(current); id = byId.GetValueOrDefault(current)?.ParentId)
        {
            if (current == ancestorId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The names of the folders from the top of the list down to <paramref name="folderId"/>, itself last: none for null,
    /// or for a folder that isn't there.
    /// </summary>
    public static IReadOnlyList<string> PathOf(IEnumerable<ProductFolder> folders, int? folderId)
    {
        var byId = folders.ToDictionary(f => f.Id);
        List<string> names = [];
        HashSet<int> seen = [];
        for (var folder = folderId is { } id ? byId.GetValueOrDefault(id) : null;
             folder is not null && seen.Add(folder.Id);
             folder = folder.ParentId is { } parentId ? byId.GetValueOrDefault(parentId) : null)
        {
            names.Add(folder.Name);
        }

        names.Reverse();
        return names;
    }

    /// <summary>
    /// Where a folder is, as the list's notices, the reports and the printouts name it: "Breads › Holiday";
    /// <see cref="TopTitle"/> for no names, the top of the list.
    /// </summary>
    public static string PathTitle(IReadOnlyCollection<string> folderNames) =>
        folderNames.Count == 0 ? TopTitle : string.Join(PathSeparator, folderNames);

    /// <summary>
    /// <see cref="PathTitle(IReadOnlyCollection{string})"/> for <paramref name="folderId"/>; the top's for null, or a
    /// folder that isn't there.
    /// </summary>
    public static string PathTitle(IEnumerable<ProductFolder> folders, int? folderId) => PathTitle(PathOf(folders, folderId));

    /// <summary>
    /// Every folder's <see cref="PathTitle(IEnumerable{ProductFolder}, int?)"/>, each worked out once, for naming where many
    /// products are: a report's or a set of printouts' rows.
    /// </summary>
    public static Func<int?, string> PathTitles(IReadOnlyCollection<ProductFolder> folders)
    {
        var titles = folders.ToDictionary(f => f.Id, f => PathTitle(folders, f.Id));
        return folderId => folderId is { } id ? titles.GetValueOrDefault(id, TopTitle) : TopTitle;
    }

    /// <summary>
    /// <paramref name="products"/> in the order the list shows them with every folder open: at the top, and in each folder, its
    /// folders first, each with all it holds, then its own products; folders and products by name. A product whose folder
    /// isn't among <paramref name="folders"/> is at the top, and so is a folder whose parents come round in a loop, as the
    /// list shows it (<see cref="IsInLoop"/>), so every product given is listed once. The order a set of products prints in.
    /// </summary>
    public static IReadOnlyList<Product> InListOrder(IEnumerable<Product> products, IEnumerable<ProductFolder> folders)
    {
        var folderList = folders.ToList();
        var byId = folderList.ToDictionary(f => f.Id);
        var productsIn = products.ToLookup(p => p.FolderId is { } id && byId.ContainsKey(id) ? (int?)id : null);
        bool IsTop(ProductFolder folder) => folder.ParentId is not { } parentId || !byId.ContainsKey(parentId) || IsInLoop(byId, folder.Id);
        var subfolders = folderList.Where(f => !IsTop(f)).ToLookup(f => f.ParentId!.Value);
        var topFolders = folderList.Where(IsTop).ToList();

        List<Product> ordered = [];
        HashSet<int> seen = [];
        foreach (var folder in ByName(topFolders))
        {
            Add(folder);
        }

        ordered.AddRange(ByProductName(productsIn[null]));
        return ordered;

        void Add(ProductFolder folder)
        {
            if (!seen.Add(folder.Id))
            {
                return;
            }

            foreach (var child in ByName(subfolders[folder.Id]))
            {
                Add(child);
            }

            ordered.AddRange(ByProductName(productsIn[folder.Id]));
        }

        static IEnumerable<ProductFolder> ByName(IEnumerable<ProductFolder> list) =>
            list.OrderBy(f => f.Name, StringComparer.CurrentCulture).ThenBy(f => f.Id);

        static IEnumerable<Product> ByProductName(IEnumerable<Product> list) =>
            list.OrderBy(p => p.Name, StringComparer.CurrentCulture).ThenBy(p => p.Id);
    }

    /// <summary>A folder can't go inside itself, or inside a folder of its own.</summary>
    public static void EnsureNotInsideItself(IEnumerable<ProductFolder> folders, int folderId, int? newParentId)
    {
        if (newParentId is { } parentId && IsInside(folders, parentId, folderId))
        {
            throw new BusinessRuleException("A folder cannot go inside itself.");
        }
    }

    /// <summary>The refusal of a name another folder beside it has: "Breads already has a folder named Holiday."</summary>
    public static BusinessRuleException NameTaken(string parentPath, string name) =>
        new($"{parentPath} already has a folder named {name}.");

    public const string MissingFolderMessage = "The folder to move it to no longer exists.";
}
