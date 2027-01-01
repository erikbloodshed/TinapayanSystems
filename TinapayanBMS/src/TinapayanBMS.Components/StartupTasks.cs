using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Components.App;
using TinapayanBMS.Presentation.App;

namespace TinapayanBMS.Components;

/// <summary>
/// What the app does as it starts, once the app is built: the database made ready for this version first
/// (DatabaseReadiness, which the sign-in panel waits for too: a restore cut short put back, and the updates this version
/// needs applied after a backup). Then, the database ready, when the copy of TinapayanRMS's recipes was last made and a
/// sync, quiet unless it fails, and another every 30 minutes while the app runs, so a recipe changed in RMS reaches the
/// screens without anyone pressing Sync. Beside them, the day's automatic backup, checked as the app starts and every hour
/// while it runs, so an app left open for days still takes one a day, and once a week the newest backup proved by
/// restoring it into a scratch database (AutomaticBackups.ProveIfDueAsync). None of it holds the window up. A database that
/// can't be made ready shows in the sign-in panel and the banner, and nothing is synced into it until it is; a backup that
/// fails is logged, and once the newest backup is getting old the window's banner says so, until one is taken. As
/// TinapayanRMS's StartupTasks, with TinapayanBMS's sync.
/// </summary>
public sealed class StartupTasks(
    DatabaseReadiness readiness,
    SyncState sync,
    AutomaticBackups backups,
    AppStatus status,
    Serilog.ILogger logger) : BackgroundService
{
    /// <summary>How often the copy is synced while the app runs.</summary>
    public static readonly TimeSpan SyncEvery = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // However it got there: the sign-in panel may make it ready after the start couldn't.
        readiness.BecameReady += () => status.WarnOfDatabase(null);
        if (await MakeDatabaseReadyAsync())
        {
            await sync.LoadAsync();
            await sync.SyncQuietlyAsync();
        }

        await BackUpDailyAsync(stoppingToken);
        await Task.WhenAll(BackUpHourlyAsync(stoppingToken), SyncEveryHalfHourAsync(stoppingToken));
    }

    // Before the first sync and the day's backup, so both are of the database as this version has it. The sign-in panel
    // shows a failure itself, and tries again from there.
    private async Task<bool> MakeDatabaseReadyAsync()
    {
        try
        {
            await readiness.EnsureReadyAsync();
            return true;
        }
        catch (Exception ex)
        {
            var failure = Failure.Of(ex);
            logger.Warning(ex, "The database is not ready for this version of the application: {Reason}", failure.Text);
            status.WarnOfDatabase(failure.Text);
            return false;
        }
    }

    // Every 30 minutes, into a database made ready: one the start couldn't make ready is asked again each time (as the
    // sign-in panel's Try Again asks), and synced into once it is. SyncState deals with what a sync meets.
    private async Task SyncEveryHalfHourAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SyncEvery);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                if (await IsDatabaseReadyAsync())
                {
                    await sync.SyncQuietlyAsync();
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is stopping.
        }
        catch (Exception ex)
        {
            logger.Error(ex, "The sync every {Minutes} minutes stopped", SyncEvery.TotalMinutes);
        }
    }

    // Whether the database is ready now; the start said why when it wasn't, so a failure here says nothing more.
    private async Task<bool> IsDatabaseReadyAsync()
    {
        try
        {
            await readiness.EnsureReadyAsync();
            return true;
        }
        catch (Exception ex)
        {
            logger.Debug(ex, "The database still is not ready for this version of the application: no sync");
            return false;
        }
    }

    private async Task BackUpHourlyAsync(CancellationToken stoppingToken)
    {
        using var hourly = new PeriodicTimer(AutomaticBackups.CheckEvery);
        try
        {
            while (await hourly.WaitForNextTickAsync(stoppingToken))
            {
                await BackUpDailyAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is stopping.
        }
    }

    // AutomaticBackups logs what it took and why it couldn't, and copies a new one to the second folder.
    private async Task BackUpDailyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await backups.RunAsync(DateTime.Now, cancellationToken);
            if (backups.LastBackupProblem is null)
            {
                status.WarnOfBackups(null);
            }
            else if (await backups.OverdueWarningAsync(DateTime.Now, cancellationToken) is { } warning)
            {
                status.WarnOfBackups(warning);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.Warning(ex, "Could not check the day's automatic backup");
        }

        await ProveWeeklyAsync(cancellationToken);
    }

    // After the day's backup, so the one proved is usually today's. What a proof found the last time shows from the start,
    // as it's kept for the Windows user: a backup that wouldn't restore is still said after a restart.
    private async Task ProveWeeklyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await backups.ProveIfDueAsync(DateTime.Now, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.Warning(ex, "Could not check whether the newest backup is due to be proved");
        }

        status.WarnOfBackupProof(backups.ProofWarning);
    }
}
