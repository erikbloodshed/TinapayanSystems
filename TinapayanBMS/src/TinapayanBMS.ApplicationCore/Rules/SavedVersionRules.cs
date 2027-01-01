using Tinapayan.Shared.Core.Rules;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// Optimistic concurrency for the records a form edits at length (a group, and with the port's later phases a mix's
/// division and a saved plan). A form's Save says which version of the record it opened (its Version, PostgreSQL's xmin,
/// as the form took it), and the save is refused if the record has been saved since: by another PC on the same database,
/// or another tab, whose save would otherwise be written over unseen. The edits stay on the form, and opening the record
/// again shows what's saved now. TinapayanRMS's, on xmin where RMS compares its records' UpdatedAt: the repository makes the
/// opened version the row's original one, so PostgreSQL itself refuses a write over a newer one (a
/// DbUpdateConcurrencyException, turned into <see cref="SavedSince"/>'s refusal) with no read-then-compare to race. A save
/// that says nothing (a new record) isn't checked.
/// </summary>
public static class SavedVersionRules
{
    /// <summary>The refusal of a save of <paramref name="name"/> made over a save since the form opened it.</summary>
    public static SavedSinceException SavedSince(string name, Exception innerException) =>
        new(SavedSinceText(name), innerException);

    /// <summary>"Someone else saved Main after you opened it, …": what a refused save says, true of every screen's form.</summary>
    public static string SavedSinceText(string name) =>
        $"Another user saved {name} after you opened it, so your changes were not saved. They are still on the form: note them, "
        + $"open {name} again without saving to see what was saved, then make your changes again.";
}
