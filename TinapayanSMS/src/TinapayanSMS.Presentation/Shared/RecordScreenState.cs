using Tinapayan.Shared.Presentation.Screens;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Presentation.Trees;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.Shared;

/// <summary>A record screen's form, its record's version being its row's xmin: what its Save, and the list's renames and moves, are checked by (SavedVersionRules).</summary>
public abstract class RecordScreenState<TSnapshot>(ILogger logger) : RecordScreenState<TSnapshot, uint, SavedVersionCheck>(logger), IRecordListHost
    where TSnapshot : class, IFormSnapshot<TSnapshot>
{
    protected override SavedVersionCheck? CheckOf(int recordId, uint? taken) => taken is { } version ? new(recordId, version) : null;
}
