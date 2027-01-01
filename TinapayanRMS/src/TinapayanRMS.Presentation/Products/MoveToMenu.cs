using Tinapayan.Shared.Presentation.Trees;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Products;

/// <summary>The Products list's Move to menus, a product's, a folder's and several rows': every folder there is, as deep as they go.</summary>
internal static class MoveToMenu
{
    /// <summary>
    /// The places in a Move to menu: the top of the list, then the folders there, each holding the folders in it in a submenu
    /// that starts with the folder itself. <paramref name="itemFor"/> makes what moving to a folder (null for the top) runs;
    /// <paramref name="leaveOut"/> are the folders not offered, with every folder in them: the ones being moved.
    /// </summary>
    public static List<TreeMenuItem> Items(IReadOnlyList<ProductFolder> folders, Func<int?, TreeMenuItem> itemFor, IReadOnlyCollection<int> leaveOut)
    {
        var byParent = folders.Where(f => !leaveOut.Contains(f.Id)).ToLookup(f => f.ParentId);
        List<TreeMenuItem> items = [itemFor(null) with { Header = ProductFolderRules.TopTitle }];
        if (FolderItems(null) is { Count: > 0 } top)
        {
            items.Add(TreeMenuItem.Separator);
            items.AddRange(top);
        }

        return items;

        // A folder with none in it is an item; one with folders in it a submenu. Only those reached from the top of the
        // list are offered, so a loop of folders left by an edit outside the app is never walked.
        List<TreeMenuItem> FolderItems(int? parentId) =>
        [
            .. byParent[parentId]
                .OrderBy(f => f.Name, StringComparer.CurrentCulture)
                .Select(f =>
                {
                    var item = itemFor(f.Id) with { Header = f.Name };
                    var inside = FolderItems(f.Id);
                    return inside.Count == 0
                        ? item
                        : new TreeMenuItem(f.Name) { Items = [item, TreeMenuItem.Separator, .. inside], IsEnabled = item.IsEnabled || inside.Any(i => i.IsEnabled) };
                }),
        ];
    }
}
