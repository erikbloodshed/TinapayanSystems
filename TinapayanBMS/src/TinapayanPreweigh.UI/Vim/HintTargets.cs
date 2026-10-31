using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Syncfusion.UI.Xaml.Grid;
using Syncfusion.UI.Xaml.Grid.Helpers;
using Syncfusion.Windows.Tools.Controls;

namespace TinapayanPreweigh.UI.Vim;

/// <summary>Something a link hint can act on: where its label goes, and what typing the label does.</summary>
internal sealed record HintTarget(Point Position, Action Activate);

/// <summary>
/// Finds what a link hint can act on in a window's content: the buttons, fields, pickers, check boxes and tabs on show,
/// and the rows of its grids that are in view. It walks only what's visible — a hidden tab and anything scrolled out of
/// view are passed over — and a grid counts as one stop: its rows are read from its row axis, never from its cells. From
/// TinapayanRMS.
/// </summary>
internal static class HintTargets
{
    // ButtonBase.OnClick raises Click and runs the Command, as a mouse click does. It's protected; ButtonAdv's automation
    // peer, which would otherwise be the way in, offers no Invoke.
    private static readonly MethodInfo OnClick = typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!;

    public static List<HintTarget> In(FrameworkElement root)
    {
        var targets = new List<HintTarget>();
        Visit(root, root, new Rect(root.RenderSize), targets);
        return targets;
    }

    private static void Visit(DependencyObject node, FrameworkElement root, Rect clip, List<HintTarget> targets)
    {
        if (node is UIElement element)
        {
            if (!element.IsVisible || !element.IsEnabled || element is ScrollBar)
            {
                return;
            }

            // What a scroll viewer or a clipping panel cuts off can't be clicked, so it gets no label.
            if (element is ScrollContentPresenter || element.ClipToBounds)
            {
                clip = Rect.Intersect(clip, BoundsIn(element, root));
                if (clip.IsEmpty)
                {
                    return;
                }
            }

            if (TryAdd(element, root, clip, targets))
            {
                return;
            }
        }

        var count = VisualTreeHelper.GetChildrenCount(node);
        for (var i = 0; i < count; i++)
        {
            Visit(VisualTreeHelper.GetChild(node, i), root, clip, targets);
        }
    }

    /// <summary>Adds <paramref name="element"/>'s targets if it's a kind that has them; true when it is, so what's inside
    /// it (a picker's button, a number box's spinners) gets none of its own.</summary>
    private static bool TryAdd(UIElement element, FrameworkElement root, Rect clip, List<HintTarget> targets)
    {
        switch (element)
        {
            case SfDataGrid grid:
                AddGridRows(grid, root, clip, targets);
                return true;
            case TextBoxBase box:
                Add(box, root, clip, targets, () => box.Focus());
                return true;
            case ComboBoxAdv picker:
                Add(picker, root, clip, targets, () => VimKeys.FocusPicker(picker));
                return true;
            case ComboBox comboBox:
                Add(comboBox, root, clip, targets, () => comboBox.Focus());
                return true;
            case TabItem tab:
                Add(tab, root, clip, targets, () =>
                {
                    tab.IsSelected = true;
                    tab.Focus();
                });
                return true;
            case ButtonBase button:
                Add(button, root, clip, targets, () => Click(button));
                return true;
            default:
                return false;
        }
    }

    private static void Add(UIElement element, FrameworkElement root, Rect clip, List<HintTarget> targets, Action activate)
    {
        var shown = Rect.Intersect(BoundsIn(element, root), clip);
        if (!shown.IsEmpty)
        {
            targets.Add(new HintTarget(shown.TopLeft, activate));
        }
    }

    /// <summary>A label on each grid row in view (the add row too), or on the grid itself when it shows none.</summary>
    private static void AddGridRows(SfDataGrid grid, FrameworkElement root, Rect clip, List<HintTarget> targets)
    {
        var shown = Rect.Intersect(BoundsIn(grid, root), clip);
        if (shown.IsEmpty)
        {
            return;
        }

        var before = targets.Count;
        if (grid.GetVisualContainer() is { } container)
        {
            var first = grid.GetFirstDataRowIndex();
            var last = grid.GetLastDataRowIndex();
            var addRow = grid.AddNewRowPosition != AddNewRowPosition.None ? grid.GetAddNewRowIndex() : -1;
            var toRoot = container.TransformToAncestor(root);
            foreach (var line in container.ScrollRows.GetVisibleLines())
            {
                var row = line.LineIndex;
                if (!(first >= 0 && row >= first && row <= last) && row != addRow)
                {
                    continue;
                }

                var top = toRoot.Transform(new Point(0, line.ClippedOrigin));
                var rowShown = Rect.Intersect(new Rect(top.X, top.Y, container.ActualWidth, Math.Max(1, line.ClippedSize)), shown);
                if (!rowShown.IsEmpty)
                {
                    targets.Add(new HintTarget(rowShown.TopLeft, () => VimKeys.OpenGridRow(grid, row)));
                }
            }
        }

        if (targets.Count == before)
        {
            targets.Add(new HintTarget(shown.TopLeft, () => grid.Focus()));
        }
    }

    /// <summary>Clicks <paramref name="button"/> as the mouse does: the keyboard to it, if it takes the keyboard, then the click.</summary>
    private static void Click(ButtonBase button)
    {
        if (button.Focusable)
        {
            button.Focus();
        }

        OnClick.Invoke(button, null);
    }

    private static Rect BoundsIn(UIElement element, FrameworkElement root) =>
        element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
}
