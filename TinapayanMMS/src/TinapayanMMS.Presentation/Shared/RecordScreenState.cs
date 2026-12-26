using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Presentation.Trees;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Shared;

/// <summary>A record screen's form, its record's version being when it was last saved (UpdatedAt): what its Save, and the list's renames and moves, are checked by (SavedVersionRules).</summary>
public abstract class RecordScreenState<TSnapshot>(ILogger logger) : RecordScreenState<TSnapshot, DateTime, SavedVersionCheck>(logger), IRecordListHost
    where TSnapshot : class, IFormSnapshot<TSnapshot>
{
    private (int Form, Guid Key) _newRecord;

    /// <summary>
    /// What the form's Save sends as a new record's key: one of its own for as long as the form holds it, so sent again as its
    /// answer was lost, it's made once (docs/adr/0054). Null for a saved record, which <see cref="RecordScreenState{TSnapshot, TVersion, TCheck}.SavedVersionToSend"/> guards.
    /// </summary>
    protected Guid? SaveKeyToSend
    {
        get
        {
            if (ShowingRecordId != 0)
            {
                return null;
            }

            if (_newRecord.Key == Guid.Empty || _newRecord.Form != FormVersion)
            {
                _newRecord = (FormVersion, Guid.NewGuid());
            }

            return _newRecord.Key;
        }
    }

    /// <summary>
    /// As the view loads: a new form open with nothing typed in it is put as New would start it now (<paramref name="renew"/>), so
    /// one left open overnight isn't saved with yesterday's date. What was typed and undone goes from the undo when that changes it:
    /// Redo would bring the old date back. <paramref name="isNew"/> is false while a saved record shows or
    /// is being read.
    /// </summary>
    protected void KeepNewFormCurrent(bool isNew, Action renew)
    {
        ArgumentNullException.ThrowIfNull(renew);
        if (isNew && ShowingRecordId == 0 && !HasUnsavedChanges)
        {
            var before = CaptureSnapshot();
            renew();
            if (!before.ShowsSameAs(CaptureSnapshot()))
            {
                History.Clear();
            }

            History.MarkClean();
        }
    }

    protected override DateTime? VersionToSend(DateTime? taken) => SavedVersionRules.OpenedAs(taken);

    protected override SavedVersionCheck? CheckOf(int recordId, DateTime? taken) => new(recordId, SavedVersionRules.OpenedAs(taken));
}
