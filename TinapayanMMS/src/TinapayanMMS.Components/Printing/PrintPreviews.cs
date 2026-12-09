using TinapayanMMS.Presentation.Printing;

namespace TinapayanMMS.Components.Printing;

/// <summary>One way to print what's open: a count sheet with what the system holds, or blind.</summary>
public sealed record PrintChoice(string Label, Printout Printout);

/// <summary>
/// The Print dialog (PrintDialog, over the window): whether it's open, and on what. A form's Print opens it on the form's
/// slip; Reports' Print on a table as it's shown. The screen it was opened over stays as it was, unsaved edits and all. One
/// per page the window loads.
/// </summary>
public sealed class PrintPreviews
{
    /// <summary>Raised when the dialog opens, closes or shows something else.</summary>
    public event Action? Changed;

    /// <summary>What the dialog offers to print, the first shown to start with; empty while it's closed.</summary>
    public IReadOnlyList<PrintChoice> Choices { get; private set; } = [];

    public bool IsOpen => Choices.Count > 0;

    public void Show(Printout printout) => Show([new PrintChoice(printout.Title, printout)]);

    public void Show(IReadOnlyList<PrintChoice> choices)
    {
        Choices = choices;
        Changed?.Invoke();
    }

    /// <summary>Closes the dialog: its ✕ or Esc, the window locking, or a move to another address.</summary>
    public void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        Choices = [];
        Changed?.Invoke();
    }
}
