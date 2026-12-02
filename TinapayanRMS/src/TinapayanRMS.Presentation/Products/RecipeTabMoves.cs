using System.Collections.ObjectModel;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Presentation.Products;

/// <summary>
/// A section's tab dragged onto another of the same role's on the Recipe Structure: it takes that one's place, the role's
/// sections between moving over one, as one undo step. Each of the role's sections is then given its place, from 1
/// (ProductUsageEdit.SortOrder), which Save keeps, so the recipe's order is the same wherever the product shows; unless the
/// order is the one they have with no places (the order they were saved in), when they're given none, so a tab dragged
/// back where it was leaves nothing to save. Only a role's sections change places: the roles keep the order Settings gives
/// them.
/// </summary>
internal static class RecipeTabMoves
{
    /// <summary>Whether <paramref name="tab"/> can take <paramref name="onto"/>'s place: two sections' tabs, of one role.</summary>
    public static bool CanMove(RecipeTab tab, RecipeTab onto) =>
        tab is SubAssemblyRecipeTab { Usage: var moving }
        && onto is SubAssemblyRecipeTab { Usage: var target }
        && !ReferenceEquals(moving, target)
        && moving.Role is { } role
        && target.Role?.Id == role.Id;

    /// <summary><paramref name="tab"/> takes <paramref name="onto"/>'s place, as one undo step; nothing when it can't (<see cref="CanMove"/>).</summary>
    public static void Move(IUndoRecorder recorder, ObservableCollection<ProductUsageEdit> sections, RecipeTab tab, RecipeTab onto)
    {
        if (!CanMove(tab, onto))
        {
            return;
        }

        var moving = ((SubAssemblyRecipeTab)tab).Usage;
        var target = ((SubAssemblyRecipeTab)onto).Usage;
        recorder.AsUndoStep(() => Move(sections, moving, target));
    }

    private static void Move(ObservableCollection<ProductUsageEdit> sections, ProductUsageEdit moving, ProductUsageEdit target)
    {
        List<ProductUsageEdit> role = [.. sections.Where(s => s.Role?.Id == moving.Role!.Id)];
        role.Remove(moving);
        role.Insert(role.IndexOf(target) + (sections.IndexOf(moving) < sections.IndexOf(target) ? 1 : 0), moving);

        // Each is replaced where it is, so its tab stays with it and shows the copy (a form open on it follows it), then
        // moved to where it sorts now, which moves its tab too.
        var unplaced = role.Select(s => s.WithSortOrder(0)).ToList();
        var isAsSaved = unplaced.Order(ProductUsageEdit.RecipeOrder).Select(s => unplaced.IndexOf(s)).SequenceEqual(Enumerable.Range(0, role.Count));
        for (var place = 0; place < role.Count; place++)
        {
            var section = role[place];
            var sortOrder = isAsSaved ? 0 : place + 1;
            if (section.SortOrder != sortOrder)
            {
                var placed = section.WithSortOrder(sortOrder);
                sections[sections.IndexOf(section)] = placed;
                role[place] = placed;
            }
        }

        var first = sections.IndexOf(sections.First(s => role.Contains(s)));
        for (var place = 0; place < role.Count; place++)
        {
            var at = sections.IndexOf(role[place]);
            if (at != first + place)
            {
                sections.Move(at, first + place);
            }
        }
    }
}
