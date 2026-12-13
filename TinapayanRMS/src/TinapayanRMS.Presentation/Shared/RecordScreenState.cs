using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Presentation.Trees;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Shared;

/// <summary>A record screen's form, its record's version being when it was last saved (UpdatedAt): what its Save, and the list's renames and moves, are checked by (SavedVersionRules).</summary>
public abstract class RecordScreenState<TSnapshot>(ILogger logger) : RecordScreenState<TSnapshot, DateTime, SavedVersionCheck>(logger), IRecordListHost
    where TSnapshot : class, IFormSnapshot<TSnapshot>
{
    protected override DateTime? VersionToSend(DateTime? taken) => SavedVersionRules.OpenedAs(taken);

    protected override SavedVersionCheck? CheckOf(int recordId, DateTime? taken) => new(recordId, SavedVersionRules.OpenedAs(taken));
}
