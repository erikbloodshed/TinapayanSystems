using System.Collections.ObjectModel;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.UseCases.Database;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>A row of Settings → Databases: a database of the app's on this PC's server, how big it is, and whether it's the installed or the open one.</summary>
public sealed class DatabaseRow(AppDatabase database, string installed, string open)
{
    public string Name => database.Name;

    /// <summary>In megabytes, as the backups' sizes are shown.</summary>
    public decimal SizeMegabytes => database.SizeBytes / (1024m * 1024m);

    public bool IsOpen => database.Name == open;

    public string Note => (database.Name == installed, IsOpen) switch
    {
        (true, true) => "Installed · Open now",
        (true, false) => "Installed",
        (false, true) => "Open now",
        _ => string.Empty,
    };
}

/// <summary>
/// Settings → Databases: the databases on this PC's server that hold the app's data, and which one the app works in for
/// this Windows user. Open switches to the one picked, after asking, by starting the app again on it; New Empty Database…
/// makes one under a name typed, then offers to open it. The installed database is the one the MSI named, which the
/// Recipe API reads whatever the app has open. The sign-in panel lists them too (Open Another Database), so a database
/// whose password is forgotten never keeps the user from the others.
/// </summary>
public sealed class DatabasesState : ScreenState, IBusyWork
{
    private readonly IDatabaseLibrary _library;
    private readonly Func<string, Task> _openDatabase;

    /// <param name="openDatabase">
    /// Starts the app again on the database named, once any unsaved changes are dealt with (DatabaseSwitch); nothing
    /// changes when the user stays.
    /// </param>
    public DatabasesState(IDatabaseLibrary library, Func<string, Task> openDatabase, ILogger logger)
        : base(logger)
    {
        _library = library;
        _openDatabase = openDatabase;

        bool Idle() => BusyText is null;

        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(() => RefreshAsync(SelectedDatabase?.Name)));
        LoadOtherNamesCommand = new ScreenCommand(() => LoadSafelyAsync(LoadOtherNamesAsync));
        RefreshCommand = new ScreenCommand(() => RunSafelyAsync(() => RefreshAsync(SelectedDatabase?.Name)), Idle);
        OpenCommand = new ScreenCommand(
            () => RunSafelyAsync(async () =>
            {
                var name = SelectedDatabase!.Name;
                if (await ConfirmDelete.Handle(ConfirmOpenText(name)))
                {
                    await _openDatabase(name);
                }
            }),
            () => Idle() && SelectedDatabase is { IsOpen: false });
        NewEmptyCommand = new ScreenCommand(() => RunSafelyAsync(NewEmptyAsync), Idle);
    }

    public ObservableCollection<DatabaseRow> Databases { get; } = [];

    /// <summary>
    /// The app's databases but the one open, by name alone (LoadOtherNamesCommand): the sign-in panel's, which waited
    /// seconds for the sizes when it read <see cref="Databases"/>. Apart from it, so a lock over this screen leaves its rows
    /// as they were.
    /// </summary>
    public ObservableCollection<string> OtherNames { get; } = [];

    private DatabaseRow? _selectedDatabase;
    public DatabaseRow? SelectedDatabase
    {
        get => _selectedDatabase;
        set => RaiseAndSetIfChanged(ref _selectedDatabase, value);
    }

    /// <summary>The database the app works in now.</summary>
    public string OpenName => _library.OpenName;

    /// <summary>The installed database, which the Recipe API reads.</summary>
    public string InstalledName => _library.InstalledName;

    private string? _busyText;
    /// <summary>What's being done while a database is made, which can take a while; null otherwise.</summary>
    public string? BusyText
    {
        get => _busyText;
        private set => RaiseAndSetIfChanged(ref _busyText, value);
    }

    /// <inheritdoc/>
    public string? KeepsWindowOpen => BusyText is null ? null
        : "A new database is being made, and closing now would cut it short. Close TinapayanRMS once it's done.";

    public ScreenCommand LoadCommand { get; }

    /// <summary>Lists <see cref="OtherNames"/>.</summary>
    public ScreenCommand LoadOtherNamesCommand { get; }

    public ScreenCommand RefreshCommand { get; }

    /// <summary>Starts the app again on the database picked, after asking.</summary>
    public ScreenCommand OpenCommand { get; }

    /// <summary>Makes a new database, empty but for what a new one starts with, under a name typed; then offers to open it.</summary>
    public ScreenCommand NewEmptyCommand { get; }

    /// <summary>Output: what was typed, or null when cancelled. The page shows the Prompts dialog (the new database's name).</summary>
    public Interaction<TextPromptRequest, string?> PromptForText { get; } = new();

    /// <summary>
    /// Starts the app again on <paramref name="name"/> with no question of its own: the sign-in panel's Open, where picking
    /// the database and pressing Open is the asking.
    /// </summary>
    public Task OpenAsync(string name) => RunSafelyAsync(() => _openDatabase(name));

    private async Task NewEmptyAsync()
    {
        var typed = await PromptForText.Handle(new TextPromptRequest(NewEmptyTitle, "Name", string.Empty, NewNameMessage));
        if (typed is null)
        {
            return;
        }

        var name = await WhileBusyAsync("Making the database…", () => Task.Run(() => _library.CreateEmptyAsync(typed, CancellationToken.None)));
        await RefreshAsync(name);
        if (await ConfirmDelete.Handle(ConfirmOpenNewText(name)))
        {
            await _openDatabase(name);
        }
    }

    public const string NewEmptyTitle = "New Empty Database";

    public const string NewNameMessage =
        "A name for the new database: letters, digits and _, such as practice or branch_2. It holds only what a new database starts with.";

    public static string ConfirmOpenText(string name) =>
        $"Open {name}?"
        + Environment.NewLine + Environment.NewLine
        + "TinapayanRMS starts again on it, and asks for its password. Anything not saved yet on the other screens is asked about first.";

    public static string ConfirmOpenNewText(string name) =>
        $"{name} is ready. Open it now?"
        + Environment.NewLine + Environment.NewLine
        + "TinapayanRMS starts again on it, and asks you to set its password. It can be opened later from Settings → Databases too.";

    /// <summary>The question after Restore as New Database (DatabaseBackupsState): the new one keeps the backup's password.</summary>
    public static string ConfirmOpenNewFromBackupText(string name) =>
        $"{name} is ready, holding the backup's data. Open it now?"
        + Environment.NewLine + Environment.NewLine
        + "TinapayanRMS starts again on it, and asks for the password the backup's data had. It can be opened later from Settings → Databases too.";

    private async Task RefreshAsync(string? selectName)
    {
        var databases = await Task.Run(() => _library.ListAsync(CancellationToken.None));
        Databases.Clear();
        foreach (var database in databases)
        {
            Databases.Add(new DatabaseRow(database, InstalledName, OpenName));
        }

        SelectedDatabase = Databases.FirstOrDefault(row => row.Name == selectName);
    }

    private async Task LoadOtherNamesAsync()
    {
        var names = await Task.Run(() => _library.ListNamesAsync(CancellationToken.None));
        OtherNames.Clear();
        foreach (var name in names.Where(name => name != OpenName))
        {
            OtherNames.Add(name);
        }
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
}
