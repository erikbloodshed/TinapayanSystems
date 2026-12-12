using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Server;

/// <summary>
/// The database brought up to this build by MMS Server: made, or backed up and migrated, and moved into the one the shop's
/// apps share where it isn't there yet (the repository's docs/adr/0004).
/// </summary>
internal static class DatabaseUpdateRun
{
    /// <summary>
    /// --update-database: what it did said, and the exit code, 1 for a database a newer server has updated. Setup runs it
    /// before it starts the service (docs/adr/0031), as Windows waits only about 30 seconds for a service to start, and a
    /// backup and the updates can take longer.
    /// </summary>
    public static Task<int> CommandAsync(WebApplication app) => DatabaseUpdateCommand.RunAsync(
        app.Services.GetRequiredService<IDatabaseUpdater>(),
        DatabaseUpdateCommand.RefusalsOf(DatabaseBackups.App.Words, DatabaseBackups.App.Oldest),
        new NpgsqlConnectionStringBuilder(app.Configuration.GetConnectionString("Default")).Database!,
        backupsFolder: null, Console.Out, Console.Error, CancellationToken.None);

    /// <summary>Before anything is served. After setup's --update-database there's nothing left to do here.</summary>
    public static async Task BeforeServingAsync(WebApplication app, ILogger log)
    {
        var update = await app.Services.GetRequiredService<IDatabaseUpdater>().UpdateAsync(applying: null, CancellationToken.None);
        if (update.Applied > 0 || update.Moved is not null)
        {
            var backup = update.Backup?.Path ?? "none";
            ServerLog.DatabaseUpdated(log, update.Applied, backup);
        }
    }
}
