using System.Collections.ObjectModel;
using System.Reactive;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using ILogger = Serilog.ILogger;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.UseCases.Database;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>A row of the Backups tab's backups: when it was taken, what took it, and how big it is.</summary>
public sealed class DatabaseBackupRow(DatabaseBackup backup)
{
    public DatabaseBackup Backup => backup;

    public DateTime TakenAt => backup.TakenAt;

    /// <summary>The database it's of, from its name; blank for a file the app didn't name.</summary>
    public string Database => backup.DatabaseName ?? string.Empty;

    public string Kind => backup.Kind switch
    {
        BackupKind.Manual => "Manual",
        BackupKind.Automatic => "Automatic",
        BackupKind.BeforeRestore => "Before restore",
        BackupKind.BeforeUpdate => "Before update",
        BackupKind.BeforeStartOver => "Before start over",
        _ => "Copied in",
    };

    /// <summary>In megabytes, as a file's size is usually read.</summary>
    public decimal SizeMegabytes => backup.SizeBytes / (1024m * 1024m);
}

/// <summary>
/// Settings' Backups tab: the backups in the backups folder, newest first, and what can be done with them. Open Folder
/// shows the folder in File Explorer; Back Up Now takes one; Copy to… puts one elsewhere, such as a USB stick; Restore and Restore from File…
/// put one back over the database, after a confirmation, and restart the app, whose screens all hold what was there before.
/// Start Over empties the database, the password with it, after a safety backup, once the database's name and the app's
/// password are typed, and restarts the app, which then asks for a new password. Restore as New Database… makes a new
/// database from the picked backup, leaving the open one as it is, and offers to open it (Settings → Databases).
/// </summary>
public sealed class DatabaseBackupsState : ScreenState, IBusyWork
{
    private readonly IBackupLibrary _backups;
    private readonly Action<string> _restartApp;
    private readonly IDatabaseLibrary? _databases;
    private readonly Func<string, Task>? _openDatabase;

    /// <summary>Set while a restore runs: closing then would cut it short, and the app restarts by itself once it's done.</summary>
    private bool _restoring;

    /// <summary>Set while Start Over runs, as <see cref="_restoring"/> is while a restore does.</summary>
    private bool _startingOver;

    public ObservableCollection<DatabaseBackupRow> Backups { get; } = [];

    private DatabaseBackupRow? _selectedBackup;
    public DatabaseBackupRow? SelectedBackup
    {
        get => _selectedBackup;
        set => RaiseAndSetIfChanged(ref _selectedBackup, value);
    }

    /// <summary>Where the backups are kept, shown so they can be found in File Explorer.</summary>
    public string Folder => _backups.Folder;

    /// <summary>Input: the backups folder, to show. The page opens it in File Explorer (IFileDialogs.ShowFolder).</summary>
    public Interaction<string, Unit> ShowFolder { get; } = new();

    /// <summary>Shows the backups folder in File Explorer, making it first if no backup has yet.</summary>
    public ScreenCommand OpenFolderCommand { get; }

    private string? _busyText;
    /// <summary>What's being done while a backup, copy or restore runs, which can take a while; null otherwise.</summary>
    public string? BusyText
    {
        get => _busyText;
        private set => RaiseAndSetIfChanged(ref _busyText, value);
    }

    /// <inheritdoc/>
    public string? KeepsWindowOpen => BusyText is null ? null
        : _restoring ? "A restore is running, and closing now would cut it short. TinapayanRMS restarts by itself once it's done."
        : _startingOver ? "Start Over is running, and closing now would cut it short. TinapayanRMS restarts by itself once it's done."
        : $"Settings → Backups is still at work ({BusyText.TrimEnd('…')}). Close TinapayanRMS once it's done.";

    /// <summary>Input: the backup's file name, to suggest. Output: where to copy it, or null when cancelled. The page shows the Save dialog (IFileDialogs).</summary>
    public Interaction<string, string?> ChooseCopyDestination { get; } = new();

    /// <summary>Output: a backup file to restore, or null when cancelled. The page shows the Open dialog (IFileDialogs).</summary>
    public Interaction<Unit, string?> ChooseBackupFile { get; } = new();

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand BackUpNowCommand { get; }

    public ScreenCommand CopyToCommand { get; }

    public ScreenCommand RestoreCommand { get; }

    public ScreenCommand RestoreFromFileCommand { get; }

    /// <summary>Makes a new database from the picked backup under a name typed, the open one untouched; then offers to open it.</summary>
    public ScreenCommand RestoreAsNewCommand { get; }

    /// <summary>Empties the database, after asking, the database's name and the app's password typed, and a safety backup.</summary>
    public ScreenCommand StartOverCommand { get; }

    /// <summary>Output: what was typed, or null when cancelled. The page shows the Prompts dialog (Start Over's name and password).</summary>
    public Interaction<TextPromptRequest, string?> PromptForText { get; } = new();

    /// <summary>What takes the day's backup and copies it to the second folder; null in a screen built without it.</summary>
    private readonly AutomaticBackups? _automatic;

    /// <summary>How the automatic backups' messages are worded.</summary>
    public static AutomaticBackupWords Words { get; } = new("The Backups tab in Settings");

    /// <summary>Where each automatic backup is copied as well; "None" when nowhere.</summary>
    public string CopyFolderText => _automatic?.CopyFolder ?? "None";

    /// <summary>Why the last automatic copy didn't go through, in amber under the folder; null when it did.</summary>
    public string? CopyProblemText => _automatic?.LastCopyProblem;

    /// <summary>Why the last automatic backup wasn't taken, in amber under the backups folder; null when it was.</summary>
    public string? BackupProblemText => _automatic?.LastBackupProblem;

    /// <summary>When the newest backup was last proved, by restoring it into a scratch copy, and what it held.</summary>
    public string ProofText => _automatic?.LastProof ?? "Not yet. Once a week, after the day's backup, the newest backup is restored into a scratch copy to prove it works.";

    /// <summary>Why the last proof failed, in amber under it; null when it went through.</summary>
    public string? ProofProblemText => _automatic?.LastProofProblem;

    /// <summary>Output: the folder to copy automatic backups to, or null when cancelled. The page shows the folder dialog (IFileDialogs).</summary>
    public Interaction<Unit, string?> ChooseCopyFolder { get; } = new();

    /// <summary>Picks the second folder each automatic backup is copied to, then copies the newest automatic one there now.</summary>
    public ScreenCommand ChooseCopyFolderCommand { get; }

    /// <summary>Stops copying automatic backups anywhere else. What was copied stays.</summary>
    public ScreenCommand ClearCopyFolderCommand { get; }

    /// <param name="restartApp">Closes the app and starts it again, after showing the message it's given.</param>
    /// <param name="databases">The app's databases, for Restore as New Database; null in a screen built without them, which can't.</param>
    /// <param name="openDatabase">Starts the app again on the database named, as Settings → Databases' Open does.</param>
    public DatabaseBackupsState(
        IBackupLibrary backups, Action<string> restartApp, ILogger logger, AutomaticBackups? automatic = null,
        IDatabaseLibrary? databases = null, Func<string, Task>? openDatabase = null)
        : base(logger)
    {
        _backups = backups;
        _restartApp = restartApp;
        _automatic = automatic;
        _databases = databases;
        _openDatabase = openDatabase;

        OpenFolderCommand = new ScreenCommand(() => RunSafelyAsync(async () =>
        {
            _backups.EnsureFolder();
            await ShowFolder.Handle(Folder);
        }));

        ChooseCopyFolderCommand = new ScreenCommand(
            () => RunSafelyAsync(async () =>
            {
                var folder = await ChooseCopyFolder.Handle(Unit.Default);
                if (folder is null || _automatic is null)
                {
                    return;
                }

                _automatic.CopyFolder = folder;
                var newest = Backups.Select(r => r.Backup).Where(b => b.Kind == BackupKind.Automatic).MaxBy(b => b.TakenAt);
                if (newest is not null)
                {
                    await WhileBusyAsync("Copying…", () => Task.Run(() => _automatic.CopyAsync(newest, CancellationToken.None)));
                }

                RaiseAutomaticBackupsChanged();
                SuccessMessage = CopyProblemText is null
                    ? $"Each automatic backup is copied to {folder} too{(newest is null ? "." : ", starting with the newest.")}"
                    : null;
            }),
            () => automatic is not null);
        ClearCopyFolderCommand = ScreenCommand.Of(
            () =>
            {
                _automatic!.CopyFolder = null;
                RaiseAutomaticBackupsChanged();
            },
            () => automatic is not null);

        bool Idle() => BusyText is null;
        bool IdleWithBackup() => BusyText is null && SelectedBackup is not null;

        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(async () =>
        {
            await RefreshAsync(SelectedBackup?.Backup.Path);
            RaiseAutomaticBackupsChanged();
        }));

        BackUpNowCommand = new ScreenCommand(
            () => RunSafelyAsync(() => WhileBusyAsync("Backing up…", async () =>
            {
                var backup = await Task.Run(() => _backups.BackUpNowAsync(CancellationToken.None));
                await RefreshAsync(backup.Path);
                SuccessMessage = $"Backed up to {Path.GetFileName(backup.Path)}.";
            })),
            Idle);

        CopyToCommand = new ScreenCommand(
            () => RunSafelyAsync(async () =>
            {
                var backup = SelectedBackup!.Backup;
                var destination = await ChooseCopyDestination.Handle(Path.GetFileName(backup.Path));
                if (destination is null)
                {
                    return;
                }

                await WhileBusyAsync("Copying…", () => Task.Run(() => _backups.CopyToAsync(backup, destination, CancellationToken.None)));
                SuccessMessage = $"Copied the backup to {destination}.";
            }),
            IdleWithBackup);

        RestoreCommand = new ScreenCommand(
            () => RunSafelyAsync(() => RestoreAsync(SelectedBackup!.Backup)),
            IdleWithBackup);

        // A file from elsewhere goes into the backups folder first, to be restored from there. If it's then refused or
        // not restored after all, the copy goes again.
        RestoreFromFileCommand = new ScreenCommand(
            () => RunSafelyAsync(async () =>
            {
                var file = await ChooseBackupFile.Handle(Unit.Default);
                if (file is null)
                {
                    return;
                }

                var copy = await WhileBusyAsync("Copying the file in…", () => Task.Run(() => _backups.CopyInAsync(file, CancellationToken.None)));
                var restored = false;
                try
                {
                    restored = await RestoreAsync(copy);
                }
                finally
                {
                    if (!restored)
                    {
                        _backups.Delete(copy);
                    }
                }
            }),
            Idle);

        StartOverCommand = new ScreenCommand(() => RunSafelyAsync(StartOverAsync), Idle);

        RestoreAsNewCommand = new ScreenCommand(
            () => RunSafelyAsync(() => RestoreAsNewAsync(SelectedBackup!.Backup)),
            () => IdleWithBackup() && databases is not null && openDatabase is not null);
    }

    /// <summary>
    /// Asks for the new database's name, suggesting one after the backup's database, makes it from <paramref name="backup"/>
    /// and offers to open it. A name the rules refuse, or a backup a restore would refuse, makes nothing.
    /// </summary>
    private async Task RestoreAsNewAsync(DatabaseBackup backup)
    {
        var typed = await PromptForText.Handle(new TextPromptRequest(
            RestoreAsNewTitle, "Name", $"{backup.DatabaseName ?? "restored"}_copy", RestoreAsNewMessage(backup)));
        if (typed is null)
        {
            return;
        }

        var name = await WhileBusyAsync(
            "Making the new database…", () => Task.Run(() => _databases!.CreateFromBackupAsync(backup, typed, CancellationToken.None)));
        if (await ConfirmDelete.Handle(DatabasesState.ConfirmOpenNewFromBackupText(name)))
        {
            await _openDatabase!(name);
        }
    }

    public const string RestoreAsNewTitle = "Restore as New Database";

    public static string RestoreAsNewMessage(DatabaseBackup backup) =>
        $"A name for a new database holding the backup taken {backup.TakenAt:MMMM d, yyyy 'at' h:mm tt}: letters, digits and _. "
        + "The database open now isn't touched.";

    /// <summary>
    /// Asks, then for the database's name and the app's password (when it has one), then empties the database and restarts
    /// the app. A wrong name or password is refused by the library (BackupLibrary.StartOverAsync), with nothing changed.
    /// </summary>
    private async Task StartOverAsync()
    {
        var database = await Task.Run(() => _backups.DatabaseNameAsync(CancellationToken.None));
        if (!await ConfirmDelete.Handle(ConfirmStartOverText(database)))
        {
            return;
        }

        var typed = await PromptForText.Handle(new TextPromptRequest(StartOverTitle, "Database name", string.Empty, $"To start over, type the database's name: {database}."));
        if (typed is null)
        {
            return;
        }

        string? password = null;
        if (await Task.Run(() => _backups.HasPasswordAsync(CancellationToken.None)))
        {
            password = await PromptForText.Handle(new TextPromptRequest(StartOverTitle, "Password", string.Empty, "And the app's password.", Password: true));
            if (password is null)
            {
                return;
            }
        }

        _startingOver = true;
        try
        {
            var safety = await WhileBusyAsync(
                "Starting over… TinapayanRMS restarts when it's done.",
                () => Task.Run(() => _backups.StartOverAsync(typed, password, CancellationToken.None)));
            _restartApp(StartedOverText(database, safety));
        }
        finally
        {
            _startingOver = false;
        }
    }

    public const string StartOverTitle = "Start Over";

    public static string ConfirmStartOverText(string database) =>
        $"Start over with an empty database in place of {database}?"
        + Environment.NewLine + Environment.NewLine
        + "Everything in it goes: every raw material, price, sub-recipe and product, the units, categories, roles and costing "
        + "defaults, the printing settings and the password. Anything not saved yet on the other screens is lost too. A safety "
        + "backup of the data as it is now is taken first, and restoring it brings everything back."
        + Environment.NewLine + Environment.NewLine
        + "TinapayanRMS restarts when it's done, and asks for a new password.";

    public static string StartedOverText(string database, DatabaseBackup safety) =>
        $"{database} is empty, as a new database is."
        + Environment.NewLine + Environment.NewLine
        + $"The data from before is in the safety backup {Path.GetFileName(safety.Path)}. TinapayanRMS restarts now, and asks for a new password.";

    /// <summary>
    /// Asks before restoring <paramref name="backup"/>, giving the day it was taken from the file itself, then restores it
    /// and restarts the app. False when the user said no.
    /// </summary>
    private async Task<bool> RestoreAsync(DatabaseBackup backup)
    {
        var header = await Task.Run(() => _backups.InspectAsync(backup, CancellationToken.None));
        var open = await Task.Run(() => _backups.DatabaseNameAsync(CancellationToken.None));
        if (!await ConfirmDelete.Handle(ConfirmRestoreText(header, open)))
        {
            return false;
        }

        _restoring = true;
        try
        {
            var restored = await WhileBusyAsync(
                "Restoring… TinapayanRMS restarts when it's done.",
                () => Task.Run(() => _backups.RestoreAsync(backup, CancellationToken.None)));
            _restartApp(RestoredText(header, restored));
            return true;
        }
        finally
        {
            _restoring = false;
        }
    }

    public static string ConfirmRestoreText(BackupHeader header, string? openDatabase = null) =>
        $"Restore the backup taken {header.TakenAt:MMMM d, yyyy 'at' h:mm tt}?"
        + Environment.NewLine + Environment.NewLine
        + (openDatabase is null || string.Equals(header.DatabaseName, openDatabase, StringComparison.Ordinal) ? string.Empty
            : $"It's a backup of {header.DatabaseName}, not of {openDatabase}, the database open now: {openDatabase}'s data is "
              + "replaced with it. To keep both, use Restore as New Database… instead."
              + Environment.NewLine + Environment.NewLine)
        + "All of the app's data is replaced with the backup's. What was saved since it was taken is lost, and so is anything "
        + "not saved yet on the other screens. A safety backup of the data as it is now is taken first."
        + Environment.NewLine + Environment.NewLine
        + "A backup from an earlier version of TinapayanRMS is brought up to date. TinapayanRMS restarts when it's done.";

    public static string RestoredText(BackupHeader header, RestoredBackup restored) =>
        $"Restored the backup taken {header.TakenAt:MMMM d, yyyy 'at' h:mm tt}."
        + (restored.UpdatesApplied switch
        {
            0 => string.Empty,
            1 => " It was brought up to date with 1 app update.",
            var count => $" It was brought up to date with {count} app updates.",
        })
        + Environment.NewLine + Environment.NewLine
        + $"The data from before is in the safety backup {Path.GetFileName(restored.SafetyBackup.Path)}. TinapayanRMS restarts now.";

    /// <summary>Lists the backups again, picking the one at <paramref name="selectPath"/> if it's still there.</summary>
    private async Task RefreshAsync(string? selectPath)
    {
        var backups = await Task.Run(_backups.List);
        Backups.Clear();
        foreach (var backup in backups)
        {
            Backups.Add(new DatabaseBackupRow(backup));
        }

        SelectedBackup = Backups.FirstOrDefault(row => row.Backup.Path == selectPath);
    }

    private async Task<T> WhileBusyAsync<T>(string text, Func<Task<T>> work)
    {
        BusyText = text;
        try
        {
            return await work();
        }
        finally
        {
            BusyText = null;
        }
    }

    private async Task WhileBusyAsync(string text, Func<Task> work)
    {
        BusyText = text;
        try
        {
            await work();
        }
        finally
        {
            BusyText = null;
        }
    }

    private void RaiseAutomaticBackupsChanged()
    {
        RaisePropertyChanged(nameof(CopyFolderText));
        RaisePropertyChanged(nameof(CopyProblemText));
        RaisePropertyChanged(nameof(BackupProblemText));
        RaisePropertyChanged(nameof(ProofText));
        RaisePropertyChanged(nameof(ProofProblemText));
    }
}
