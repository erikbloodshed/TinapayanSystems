namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// A record a form holds with unsaved changes, and the version it took it at (its xmin): what a rename from a record view's
/// list sends with its write, one from each tab holding the record, so that write is refused over a save made since, as
/// the form's own Save would be (SavedVersionRules). Only those records are checked: nothing is typed about the others.
/// TinapayanRMS's, on xmin.
/// </summary>
public sealed record SavedVersionCheck(int RecordId, uint OpenedVersion);
