using System.Collections.ObjectModel;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;
using TinapayanMMS.UseCases.Items;

namespace TinapayanMMS.Presentation.Items;

/// <summary>Which column the Items table is in order of (ItemsList.SortedBy), each a way of reading the same rows.</summary>
public enum ItemsColumn
{
    /// <summary>The item's name, and its code under it.</summary>
    Name,

    /// <summary>The category it's filed in, then the names within each.</summary>
    Category,

    /// <summary>What it has in stock, then the names within equal stock.</summary>
    Stock,
}

/// <summary>
/// A row of the Items table: an item as the list shows it, or the row a new one is named in (<see cref="IsNew"/>), kept
/// while the item is listed, so a fresh copy (after a load, a move or a rename) updates it rather than replacing it and
/// the row picked stays picked.
/// </summary>
public sealed class ItemRow(ItemSummary item) : ListTreeNode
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

    /// <summary>The table has no folders: every row is an item's (ListTreeNode, which the tree the table is drawn by takes).</summary>
    public override bool IsFolder => false;

    /// <summary>The row New adds while its name is typed into it, and until the item is saved: no menu, no load.</summary>
    public bool IsNew => Item.Id == 0;
}

/// <summary>
/// The rows of the Items table (ItemsList.Rows; ItemsListCard draws them), flat and in the order the list says: inFlow's
/// way, in place of the folders by category the list had (docs/plan/build-plan.md, 2026-12-18). The new item's row comes
/// first, until Save gives the item a row of its own.
/// </summary>
public sealed class ItemRows
{
    private readonly TreeLeaves<ItemSummary, ItemRow> _rows = new(i => i.Id, i => new ItemRow(i), (row, item) => row.Item = item);

    /// <summary>The rows as the table draws them, top to bottom.</summary>
    public ObservableCollection<ItemRow> Rows { get; } = [];

    /// <summary>The new item's row while it's being named, or null for none.</summary>
    public ItemRow? PendingItem { get; private set; }

    /// <summary>The item's row, or null while the list doesn't show it (a search).</summary>
    public ItemRow? Find(int itemId) => _rows.Find(itemId);

    /// <summary>The category a new item started from a row takes: the picked item's; none for no row.</summary>
    public static int? NewItemCategory(object? row) => row is ItemRow { IsNew: false } picked ? picked.Item.CategoryId : null;

    /// <summary>Adds the row the form's new item is named in, first in the table; one at a time.</summary>
    public ItemRow BeginNewItem(ItemSummary item)
    {
        EndNewItem();
        var row = PendingItem = new ItemRow(item);
        Rows.Insert(0, row);
        return row;
    }

    public void EndNewItem()
    {
        if (PendingItem is { } row)
        {
            PendingItem = null;
            Rows.Remove(row);
        }
    }

    /// <summary>Filing each of <paramref name="items"/> under <paramref name="categoryId"/>, leaving out any there already: Move To.</summary>
    public static IReadOnlyList<ItemMove> MovesTo(int? categoryId, IEnumerable<ItemSummary> items) =>
        [.. items.Where(i => i.CategoryId != categoryId).Select(i => new ItemMove(i.Id, categoryId))];

    /// <summary>
    /// Brings the table in line with <paramref name="items"/>, which the list has searched and put in order: each item's row
    /// is kept and given its fresh copy, rows of items no longer listed go, and the new item's row stays first.
    /// </summary>
    public void Refresh(IReadOnlyList<ItemSummary> items)
    {
        _rows.Merge(items);
        List<ItemRow> wanted = [.. _rows.RowsOf(items)];
        if (PendingItem is { } pending)
        {
            wanted.Insert(0, pending);
        }

        for (var i = Rows.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(Rows[i]))
            {
                Rows.RemoveAt(i);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            if (i >= Rows.Count)
            {
                Rows.Add(wanted[i]);
            }
            else if (!ReferenceEquals(Rows[i], wanted[i]))
            {
                var at = Rows.IndexOf(wanted[i]);
                if (at >= 0)
                {
                    Rows.Move(at, i);
                }
                else
                {
                    Rows.Insert(i, wanted[i]);
                }
            }
        }
    }
}
