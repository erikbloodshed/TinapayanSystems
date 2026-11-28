using Microsoft.AspNetCore.Components;

namespace TinapayanBMS.Components.Printing;

/// <summary>
/// One printout the Print dialog offers: its name in the dialog's picker, the PDF file Export to PDF suggests, and the
/// document it draws (a WeighingSheet, a LabelSheet, the plan).
/// </summary>
public sealed record PrintChoice(string Label, string FileName, RenderFragment Document);

/// <summary>
/// The Print dialog (PrintDialog, over the window): whether it's open, and on which printouts. Record Packs and Prepare's
/// Print open it on a session's weighing sheet and labels, through ScreenLinks. The screen it was opened over stays as it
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
