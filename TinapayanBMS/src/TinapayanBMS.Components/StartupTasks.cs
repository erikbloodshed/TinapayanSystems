using TinapayanBMS.Presentation.App;

namespace TinapayanBMS.Components;

/// <summary>
/// What the app does as it starts, once the app is built: when the copy of TinapayanRMS's recipes was last made, then a
/// sync, quiet unless it fails, and another every 30 minutes while the app runs, so a recipe changed in RMS reaches the
/// screens without anyone pressing Sync, as the WPF app's window did. None of it holds the window up: the screens read the
/// copy as it is meanwhile. A sync that fails says so on the page (SyncState). As TinapayanRMS's StartupTasks, which its
/// database and backups come into with the port.
/// </summary>
public sealed class StartupTasks(SyncState sync, Serilog.ILogger logger) : BackgroundService
{
    /// <summary>How often the copy is synced while the app runs.</summary>
    public static readonly TimeSpan SyncEvery = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await sync.LoadAsync();
        await sync.SyncQuietlyAsync();

        using var timer = new PeriodicTimer(SyncEvery);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await sync.SyncQuietlyAsync();
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is stopping.
        }
        catch (Exception ex)
        {
            // SyncState deals with what a sync meets; anything else ends the timer, and is logged.
            logger.Error(ex, "The sync every {Minutes} minutes stopped", SyncEvery.TotalMinutes);
        }
    }
}
