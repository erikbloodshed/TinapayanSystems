using Microsoft.AspNetCore.Components;

namespace TinapayanSMS.Components.Printing;

/// <summary>
/// One printout the Print dialog offers: its name in the dialog's picker, the PDF file Export to PDF suggests, and the
/// document it draws (a sales order, an invoice, once they print).
/// </summary>
public sealed record PrintChoice(string Label, string FileName, RenderFragment Document);

/// <summary>
/// The Print dialog (PrintDialog, over the window): whether it's open, and on which printouts. A screen's Print will open it,
/// through ScreenLinks, once a sales order prints (PLAN.md's open items). The screen it was opened over stays as it
/// was. One per page the window loads. As TinapayanRMS's, which offers its own printouts.
/// </summary>
public sealed class PrintPreviews
{
    /// <summary>Raised when the dialog opens, closes or shows something else.</summary>
    public event Action? Changed;

    /// <summary>The printouts the dialog offers, the first shown first; none while it's closed.</summary>
    public IReadOnlyList<PrintChoice> Choices { get; private set; } = [];

    public bool IsShowing => Choices.Count > 0;

    public void Show(IReadOnlyList<PrintChoice> choices)
    {
        Choices = choices;
        Changed?.Invoke();
    }

    /// <summary>Closes the dialog: its ✕ or Esc, the window locking, or a move to another address.</summary>
    public void Close()
    {
        if (!IsShowing)
        {
            return;
        }

        Choices = [];
        Changed?.Invoke();
    }
}
