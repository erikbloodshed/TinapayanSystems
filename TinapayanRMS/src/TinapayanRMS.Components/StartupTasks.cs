using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Components.App;
using TinapayanRMS.Presentation.App;

namespace TinapayanRMS.Components;

/// <summary>
/// What the app does as it starts, once the app is built: the database made ready for this version (DatabaseReadiness,
/// which the sign-in panel waits for too: a restore cut short put back, and the updates this version needs applied after
/// a backup), then the day's automatic backup, checked as the app starts and every hour while it runs, so an app left
/// open for days still takes one a day. Neither holds the window up. A database that can't be made ready shows in the
/// sign-in panel, and in the banner for a check that started signed in; a backup that fails is logged, and once the
/// newest backup is getting old the window's banner says so (AutomaticBackups.OverdueWarningAsync), until one is taken.
/// Once a week, after the day's backup, the newest backup is proved by restoring it into a scratch database
/// (AutomaticBackups.ProveIfDueAsync); one that won't restore is said in the banner until one does.
/// </summary>
public sealed class StartupTasks(
    DatabaseReadiness readiness,
    AutomaticBackups backups,
    AppStatus status,
    Serilog.ILogger logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // However it got there: the sign-in panel may make it ready after the start couldn't.
        readiness.BecameReady += () => status.WarnOfDatabase(null);
        await MakeDatabaseReadyAsync();
        await BackUpDailyAsync(stoppingToken);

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

    // Before the day's backup, so the backup is of the database as this version has it. The sign-in panel shows a failure
    // itself, and tries again from there.
    private async Task MakeDatabaseReadyAsync()
    {
        try
        {
            await readiness.EnsureReadyAsync();
        }
        catch (Exception ex)
        {
            var failure = Failure.Of(ex);
            logger.Warning(ex, "The database is not ready for this version of the application: {Reason}", failure.Text);
            status.WarnOfDatabase(failure.Text);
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
