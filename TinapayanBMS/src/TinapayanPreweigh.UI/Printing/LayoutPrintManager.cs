using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Xps;
using Serilog;
using Syncfusion.Windows.Shared.Printing;
namespace TinapayanPreweigh.UI.Printing;

/// <summary>
/// What Syncfusion's print pane (PrintPreview, in Syncfusion.Shared.WPF) prints: a printout (<see cref="IPrintLayout"/>),
/// laid out again whenever the pane's paper, margins or orientation change, or another printout is picked
/// (<see cref="LayOutWith"/>), each page handed over newly built. A session's weighing sheet and labels, and a plan, all print
/// through it (2026-10-31; it was the packs' own PackPrintManager). As TinapayanRMS's ProductPrintManager, which this
/// follows: the pane asks for its pages one at a time as it scrolls, and printing asks for every page again.
/// </summary>
public sealed class LayoutPrintManager(Func<Size, IPrintLayout> layoutFor) : PrintManager(new PrintSettingsBase())
{
    private Func<Size, IPrintLayout> _layoutFor = layoutFor;
    private IPrintLayout? _layout;

    /// <summary>Prints another printout, laid out on the paper, margins and orientation already picked.</summary>
    public void LayOutWith(Func<Size, IPrintLayout> layoutFor)
    {
        _layoutFor = layoutFor;
        _layout = null;
        OnPrintPropertyChanged();
    }

    /// <summary>The printout couldn't be handed to the printer. The pane reports nothing itself, so the window says so.</summary>
    public event EventHandler<Exception>? PrintFailed;

    /// <summary>What a page leaves for the printout: the paper, in the orientation picked, less its margins.</summary>
    public Size PrintableSize => new(
        Math.Max(0, PageWidth - PageMargin.Left - PageMargin.Right),
        Math.Max(0, PageHeight - PageMargin.Top - PageMargin.Bottom - PageHeaderHeight - PageFooterHeight));

    /// <summary>Lays the printout out for the page as it's now set up: called by the pane on every change to the page.</summary>
    protected override void ComputePageCount()
    {
        _layout = _layoutFor(PrintableSize);
        PageCount = _layout.PageCount;
    }

    /// <summary>
    /// Puts page <paramref name="pageIndex"/> (from 1) in <paramref name="pageControl"/>, built anew: the pane reuses one
    /// control as it scrolls, and the printer asks with new ones. The paper is white and unframed.
    /// </summary>
    protected override PrintPageControl CreatePage(int pageIndex, PrintPageControl pageControl)
    {
        _layout ??= _layoutFor(PrintableSize);
        pageControl.PageIndex = pageIndex;
        pageControl.Background = _layout.Paper;
        pageControl.BorderThickness = new Thickness(0);
        pageControl.Content = _layout.BuildPage(pageIndex);
        return pageControl;
    }

    /// <summary>
    /// Prints the pages in the pane's range to the printer picked there, on the printer's own ticket with the pane's choices
    /// on it (<see cref="JobTicket"/>). A failure is logged and reported (<see cref="PrintFailed"/>) where the base class
    /// swallows it.
    /// </summary>
    protected override void PrintDocument(PrintDialog printDialog, bool? canPrint)
    {
        if (canPrint != true)
        {
            return;
        }

        try
        {
            _layout ??= _layoutFor(PrintableSize);
            var (from, to) = printDialog.PageRange is { PageFrom: > 0, PageTo: > 0 } range
                ? (range.PageFrom, Math.Min(range.PageTo, PageCount))
                : (1, PageCount);

            var document = new FixedDocument();
            for (var index = from; index <= to; index++)
            {
                var page = new FixedPage { Width = PageWidth, Height = PageHeight };
                page.Children.Add(CreatePage(index));
                var content = new PageContent();
                ((IAddChild)content).AddChild(page);
                document.Pages.Add(content);
            }

            if (printDialog.PrintQueue is { } queue)
            {
                printDialog.PrintTicket = JobTicket(queue, printDialog.PrintTicket);
            }

            printDialog.PrintDocument(document.DocumentPaginator, _layout.DocumentName);
        }
        catch (PrintingCanceledException)
        {
            // Cancelled where the printer asked something, such as Microsoft Print to PDF's file name: nothing to report.
        }
        catch (Exception ex) when (ex is PrintSystemException or XpsException or InvalidOperationException or System.IO.IOException or UnauthorizedAccessException)
        {
            Log.Error(ex, "Printing {Document} to {Printer} failed", _layout?.DocumentName, printDialog.PrintQueue?.FullName);
            PrintFailed?.Invoke(this, ex);
        }
    }

    /// <summary>
    /// The job's ticket: the printer's own, with the paper, orientation, copies and collation picked in the pane on it. Not
    /// the pane's own ticket, which Microsoft Print to PDF can't read (found in TinapayanRMS: its PDF came out empty). The
    /// paper is the printer's own size nearest the page, to 2 px either way; with none that near, the printer's default stays.
    /// </summary>
    private PrintTicket JobTicket(PrintQueue queue, PrintTicket chosen)
    {
        var width = Math.Min(PageWidth, PageHeight);
        var height = Math.Max(PageWidth, PageHeight);
        var choices = new PrintTicket
        {
            PageOrientation = PageOrientation == PrintOrientation.Landscape
                ? System.Printing.PageOrientation.Landscape
                : System.Printing.PageOrientation.Portrait,
            CopyCount = chosen.CopyCount,
            Collation = chosen.Collation,
            PageMediaSize = queue.GetPrintCapabilities().PageMediaSizeCapability.FirstOrDefault(paper =>
                Math.Abs((paper.Width ?? 0) - width) < 2 && Math.Abs((paper.Height ?? 0) - height) < 2),
        };

        return queue.MergeAndValidatePrintTicket(queue.UserPrintTicket ?? queue.DefaultPrintTicket, choices).ValidatedPrintTicket;
    }
}
