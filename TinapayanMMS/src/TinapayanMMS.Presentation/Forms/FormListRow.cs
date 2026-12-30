using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Trees;

namespace TinapayanMMS.Presentation.Forms;

/// <summary>
/// A numbered form as a list of forms shows it (an order, a transfer, a count sheet): its number, or null for a draft that
/// has none yet; its status in the words its form has, and where that comes in the steps it goes through
/// (<paramref name="Step"/>, what's still to do first), and its badge's colour (<paramref name="Tone"/>); its day; what it's about (the supplier, the department, its
/// remarks), in its number's tooltip; and what its status leaves out ("40% received"), in the status's.
/// </summary>
public sealed record FormListEntry(int Id, string? Number, string Status, FormTone Tone, int Step, DateOnly Date, string? About, string? StatusNote = null, bool CanDelete = false);

/// <summary>Some of a list's forms (FormsList.Filter): "Unreceived".</summary>
public sealed record FormsFilter(string Name, Func<FormListEntry, bool> Shows);

/// <summary>Which column a list of forms is in order of (FormsList.SortedBy).</summary>
public enum FormsColumn
{
    /// <summary>The form's number; drafts without one come before the first.</summary>
    Number,

    /// <summary>Its status, by the steps a form goes through, the newest first within each.</summary>
    Status,

    /// <summary>The form's own day.</summary>
    Date,
}

/// <summary>
/// A row of a list of forms: a form, or a new one until it's saved (<see cref="IsNew"/>), kept while the form is listed, so a
/// fresh copy updates it rather than replacing it and the row picked stays picked.
/// </summary>
public sealed class FormListRow(FormListEntry entry) : ListTreeNode
{
    private FormListEntry _entry = entry;

    /// <summary>The row of a new form called <paramref name="title"/>, not saved yet.</summary>
    internal static FormListRow New(string title) => new(new FormListEntry(0, title, "Not saved yet", FormTone.Draft, 0, default, null));

    public FormListEntry Entry
    {
        get => _entry;
        internal set
        {
            if (_entry != value)
            {
                _entry = value;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(Title));
            }
        }
    }

    /// <summary>The Number column; a dash for a draft numbered only as it's posted.</summary>
    public override string Title => Entry.Number ?? "—";

    public override AppIcon? Icon => null;

    /// <summary>The table has no folders: every row is a form's.</summary>
    public override bool IsFolder => false;

    /// <summary>The row of a new form, not saved yet: it has no menu and loads nothing.</summary>
    public bool IsNew => Entry.Id == 0;

    /// <summary>The date column.</summary>
    public string DateText => IsNew ? string.Empty : Entry.Date.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    /// <summary>Whether the list's search finds the form: by anything its row shows or says in its tooltips.</summary>
    internal bool Holds(string text) =>
        new[] { Entry.Number, Entry.Status, DateText, Entry.About, Entry.StatusNote }.Any(t => t?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true);
}
