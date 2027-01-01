using Tinapayan.Shared.Core.Rules;

namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>What TinapayanRMS says of a backup or a database it refuses (the shared BackupRules).</summary>
public static class BackupTexts
{
    public static BackupWords Words { get; } = new("TinapayanRMS");

    /// <summary>A backup from before the oldest update this version can bring one up from (DataUpgrades): what's said of it.</summary>
    public const string TooOldText =
        "That backup is older than this version can bring up to date: its prices and packaging lines need an update that version 1.0.678 was the last to have, so it was not restored. Nothing has changed: restore it with TinapayanRMS 1.0.678 first, then update the application.";

    /// <summary>The app's own database, from before the oldest update this version can bring one up from: as <see cref="TooOldText"/>.</summary>
    public const string DatabaseTooOldText =
        "The database is older than this version can bring up to date: its prices and packaging lines need an update that version 1.0.678 was the last to have, so the application left it alone. Nothing was changed: open it with TinapayanRMS 1.0.678 first, then install this version.";
}
