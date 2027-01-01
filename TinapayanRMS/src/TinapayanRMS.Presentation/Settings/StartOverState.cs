using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.UseCases.Database;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Reset Database page: empties the database, the password with it, after a safety backup, once the database's name
/// and the app's password are typed, and restarts the app, which then asks for a new password. A trial's data gone before
/// the business's real recipes go in.
/// </summary>
public sealed class StartOverState : ScreenState, IBusyWork
{
    private readonly IBackupLibrary _backups;
    private readonly Action<string> _restartApp;

    /// <param name="backups">What takes the safety backup and empties the database.</param>
    /// <param name="restartApp">Closes the app and starts it again, after showing the message it's given.</param>
    /// <param name="logger">Where a failure is logged.</param>
    public StartOverState(IBackupLibrary backups, Action<string> restartApp, ILogger logger)
        : base(logger)
    {
        _backups = backups;
        _restartApp = restartApp;
        StartOverCommand = new ScreenCommand(() => RunSafelyAsync(StartOverAsync), () => BusyText is null);
    }

    private string? _busyText;

    /// <summary>What's being done while the database is emptied, which can take a while; null otherwise.</summary>
    public string? BusyText
    {
        get => _busyText;
        private set => RaiseAndSetIfChanged(ref _busyText, value);
    }

    /// <inheritdoc/>
    public string? KeepsWindowOpen => BusyText is null ? null
        : "Reset Database in progress. TinapayanRMS restarts when done.";

    /// <summary>Empties the database, after asking, the database's name and the app's password typed, and a safety backup.</summary>
    public ScreenCommand StartOverCommand { get; }

    /// <summary>Output: what was typed, or null when cancelled. The page shows the Prompts dialog (the name and the password).</summary>
    public Interaction<TextPromptRequest, string?> PromptForText { get; } = new();

    /// <summary>
    /// Asks, then for the database's name and the app's password (when it has one), then empties the database and restarts
    /// the app. A wrong name or password is refused by the library (BackupLibrary.StartOverAsync), with nothing changed.
    /// </summary>
    private async Task StartOverAsync()
    {
        var database = await Task.Run(() => _backups.DatabaseNameAsync(CancellationToken.None));
        if (!await ConfirmDelete.Handle(ConfirmText(database)))
        {
            return;
        }

        var typed = await PromptForText.Handle(new TextPromptRequest(Title, "Database name", string.Empty, $"To reset the database, enter the database's name: {database}."));
        if (typed is null)
        {
            return;
        }

        string? password = null;
        if (await Task.Run(() => _backups.HasPasswordAsync(CancellationToken.None)))
        {
            password = await PromptForText.Handle(new TextPromptRequest(Title, "Password", string.Empty, "And the application's password.", Password: true));
            if (password is null)
            {
                return;
            }
        }

        BusyText = "Resetting the database… TinapayanRMS restarts when done.";
        try
        {
            var safety = await Task.Run(() => _backups.StartOverAsync(typed, password, CancellationToken.None));
            _restartApp(DoneText(database, safety));
        }
        finally
        {
            BusyText = null;
        }
    }

    public const string Title = "Reset Database";

    public static string ConfirmText(string database) =>
        $"Reset to an empty database in place of {database}?"
        + Environment.NewLine + Environment.NewLine
        + "All data, settings and the password are deleted. Unsaved changes are lost. "
        + "A safety backup is taken first."
        + Environment.NewLine + Environment.NewLine
        + "TinapayanRMS restarts when done and asks for a new password.";

    public static string DoneText(string database, DatabaseBackup safety) =>
        $"{database} is now empty."
        + Environment.NewLine + Environment.NewLine
        + $"Safety backup: {Path.GetFileName(safety.Path)}. TinapayanRMS restarts now and asks for a new password.";
}
