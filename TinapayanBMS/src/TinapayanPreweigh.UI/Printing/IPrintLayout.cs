using System.Windows;
using System.Windows.Media;

namespace TinapayanPreweigh.UI.Printing;

/// <summary>
/// A printout laid out for a page's printable area, its pages built anew on request (LayoutPrintManager): a session's
/// weighing sheet or labels (PackPrintLayout), or a plan (PlanPrintLayout).
/// </summary>
public interface IPrintLayout
{
    /// <summary>How many pages the printout takes: always at least one.</summary>
    int PageCount { get; }

    /// <summary>The paper the pages are on.</summary>
    Brush Paper { get; }

    /// <summary>The print job's name.</summary>
    string DocumentName { get; }

    /// <summary>Page <paramref name="pageNumber"/> (from 1), newly built.</summary>
    FrameworkElement BuildPage(int pageNumber);
}

/// <summary>One printout the print window offers: its name under the pane, and how it's laid out for a page.</summary>
public sealed record PrintChoice(string Label, Func<Size, IPrintLayout> LayoutFor);
