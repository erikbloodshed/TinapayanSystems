using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure;

/// <summary>
/// The app's --update-database (docs/adr/0023): the installed database brought up to this version with no window, as setup
/// does before it starts the Recipe API and keeps the install. It does what the app does as it opens (IDatabaseUpdater):
/// a restore cut short is put back, a database that isn't there is made, and one that's behind is backed up (Before
/// update) and updated. It says what it did on standard output, a line at a time, for setup to show. A database a newer
/// version updated, one too old for this version, or one that isn't the app's, is refused on standard error, nothing
/// changed (<see cref="Refused"/>); anything else that stops it is said there too (<see cref="Failed"/>). Where the
/// backups folder is kept for another Windows user, it leaves the update to the app (<see cref="LeftToTheApp"/>).
/// </summary>
public static class DatabaseUpdateCommand
{
    /// <summary>The switch on the app's command line.</summary>
    public const string Switch = "--update-database";

    /// <summary>The database is up to date.</summary>
    public const int Done = 0;

    /// <summary>
    /// The database isn't this version's to update: a newer one updated it, it's older than this version can bring up to
    /// date, or it isn't the app's. Nothing changed.
    /// </summary>
    public const int Refused = 1;

    /// <summary>Something else stopped it: PostgreSQL, the backup, an update.</summary>
    public const int Failed = 2;

    /// <summary>
    /// The database is behind, but the backups folder is kept for another Windows user (BackupFolder), whose folder a
    /// backup taken as this one would take from them: nothing changed, and the app brings the database up to date as it
    /// next opens for that user, after a backup of its own.
    /// </summary>
    public const int LeftToTheApp = 3;

    // The app's own refusals (BackupRules), each with nothing changed: any other rule that stops the update is a failure.
    private static readonly HashSet<string> Refusals =
        [BackupRules.DatabaseFromLaterVersionText, BackupRules.DatabaseTooOldText, BackupRules.DatabaseNotThisAppsText];

    /// <summary>Whether <paramref name="args"/> (the process's command line) ask for it.</summary>
    public static bool IsAsked(IEnumerable<string> args) => args.Contains(Switch, StringComparer.OrdinalIgnoreCase);

    /// <param name="configuration">The app's own settings, to the installed database: never a Windows user's choice in Settings → Databases.</param>
    /// <param name="backupsFolder">Where the Before update backup goes: the shop's backups folder, or a test's.</param>
    public static async Task<int> RunAsync(IConfiguration configuration, string backupsFolder, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var database = InstallationSettings.DatabaseOf(configuration);
        await using var services = new ServiceCollection()
            .AddTinapayanRMSDatabase(configuration)
            .AddDatabaseUpdates(configuration, backupsFolder)
            .BuildServiceProvider();
        try
        {
            var update = await services.GetRequiredService<IDatabaseUpdater>().UpdateAsync(count =>
            {
                // Told before the backup is taken, so nothing has changed yet.
                if (OperatingSystem.IsWindows() && BackupFolder.IsAnotherUsers(backupsFolder))
                {
                    throw new LeftToTheAppException();
                }

                output.WriteLine($"{Updates(count)} to apply to {database}");
            }, cancellationToken);
            foreach (var line in Said(update, database))
            {
                await output.WriteLineAsync(line.AsMemory(), cancellationToken);
            }

            return Done;
        }
        catch (Exception stopped) when (stopped is not OperationCanceledException)
        {
            var code = ExitCodeFor(stopped);
            if (code == LeftToTheApp)
            {
                await output.WriteLineAsync(
                    $"{database} is behind, but the backups folder ({backupsFolder}) is kept for another Windows user: the app brings it up to date as it opens for them, after a backup of its own".AsMemory(),
                    CancellationToken.None);
            }
            else
            {
                await error.WriteLineAsync(
                    (code == Refused ? stopped.Message : $"{database} couldn't be brought up to this version: {Failure.FirstLine(stopped.Message)}").AsMemory(),
                    CancellationToken.None);
            }

            return code;
        }
    }

    /// <summary>
    /// How an update that stopped ends: one of the app's own refusals (BackupRules) as <see cref="Refused"/>, the backups
    /// folder another user's as <see cref="LeftToTheApp"/>, and anything else, any other rule included (pg_dump not found),
    /// as <see cref="Failed"/>.
    /// </summary>
    internal static int ExitCodeFor(Exception stopped) => stopped switch
    {
        LeftToTheAppException => LeftToTheApp,
        BusinessRuleException refused when Refusals.Contains(refused.Message) => Refused,
        _ => Failed,
    };

    /// <summary>What an update did, a line at a time, in the order it did it.</summary>
    private static IEnumerable<string> Said(DatabaseUpdate update, string database)
    {
        if (update.RecoveredRestore)
        {
            yield return $"Put back the restore of {database} that was cut short";
        }

        if (update.Created)
        {
            yield return $"Made {database}, with all {Updates(update.Applied)}";
            yield break;
        }

        if (update.Backup is { } backup)
        {
            yield return $"Backed {database} up first, to {backup.Path}";
        }

        yield return update.Applied == 0
            ? $"{database} is up to date: nothing to apply"
            : $"{database} is up to date: {Updates(update.Applied)} applied";
    }

    private static string Updates(int count) => count == 1 ? "1 update" : $"{count} updates";

    /// <summary>The update stopped before its backup, the backups folder being another Windows user's.</summary>
    internal sealed class LeftToTheAppException() : Exception("The backups folder is kept for another Windows user.");
}
