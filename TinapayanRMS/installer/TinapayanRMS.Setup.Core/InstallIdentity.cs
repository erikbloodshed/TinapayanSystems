namespace TinapayanRMS.Setup.Core;

/// <summary>
/// Every name an install of TinapayanRMS takes on a PC (docs/adr/0023): its folders, registry key, Apps &amp; features entry,
/// the Recipe API's service and firewall rule, the database it installs by default, and setup's own journal and task.
/// <see cref="Shop"/> is the one the shop's PCs have; <see cref="ForTest"/> is a test copy a developer installs beside it,
/// which can't touch it. The PostgreSQL install and its kept postgres password are the PC's, whichever install uses them,
/// and so are the shop's backups folder and the Windows user's own pgpass.conf, which the app reads wherever it's installed.
/// </summary>
public sealed record InstallIdentity
{
    private InstallIdentity(string name, string displayName, string serviceName, int port, string database, string readerRole)
    {
        Name = name;
        DisplayName = displayName;
        ServiceName = serviceName;
        Port = port;
        Database = database;
        ReaderRole = readerRole;
    }

    /// <summary>The shop's TinapayanRMS: Program Files\TinapayanRMS, the Recipe API's service TinapayanRMSRecipeApi on port 5290.</summary>
    public static InstallIdentity Shop { get; } = new("TinapayanRMS", "TinapayanRMS", "TinapayanRMSRecipeApi", 5290, "tinapayanrms", "tinapayanrms_reader");

    /// <summary>The port a test copy's Recipe API listens on: 5290 is the shop's.</summary>
    public const int TestPort = 5297;

    /// <summary>
    /// A test copy, named <paramref name="name"/> (letters and digits): Program Files\TinapayanRMS-Test, the Recipe API's
    /// service TinapayanRMSRecipeApiTest on port 5297, reading as tinapayanrms_reader_test, the database
    /// tinapayanrms_setuptest.
    /// </summary>
    public static InstallIdentity ForTest(string name)
    {
        if (name.Length is 0 or > 20 || !name.All(char.IsAsciiLetterOrDigit))
        {
            throw new ArgumentException("A test copy's name is letters and digits, at most 20.", nameof(name));
        }

        return new InstallIdentity($"TinapayanRMS-{name}", $"TinapayanRMS ({name})", $"TinapayanRMSRecipeApi{name}", TestPort,
            $"tinapayanrms_setup{name.ToLowerInvariant()}", $"tinapayanrms_reader_{name.ToLowerInvariant()}");
    }

    /// <summary>The folder and key name: TinapayanRMS, or TinapayanRMS-Test.</summary>
    public string Name { get; }

    /// <summary>The name in Apps &amp; features and on the shortcuts.</summary>
    public string DisplayName { get; }

    /// <summary>The Recipe API's Windows service.</summary>
    public string ServiceName { get; }

    /// <summary>The Recipe API's port (HTTP, TCP).</summary>
    public int Port { get; }

    /// <summary>The database a first install gives the app, unless another is chosen (src/TinapayanRMS.Maui/appsettings.json's).</summary>
    public string Database { get; }

    /// <summary>
    /// The role the Recipe API reads the database as (New-DatabaseReader.ps1's, docs/adr/0021): setup gives it a new
    /// password as it sets the Recipe API up, so a test copy has one of its own, and the shop's Recipe API keeps signing in.
    /// </summary>
    public string ReaderRole { get; }

    public bool IsShop => Name == Shop.Name;

    public string InstallFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Name);

    /// <summary>The new version, beside the installed one until it's swapped in.</summary>
    public string StagedFolder => InstallFolder + ".new";

    /// <summary>The installed version, set aside while the new one is swapped in, until the install is done.</summary>
    public string AsideFolder => InstallFolder + ".rollback";

    public string DataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Name);

    /// <summary>The Recipe API's settings (its key, the role it reads as) and that role's password (docs/adr/0021).</summary>
    public string RecipeApiDataFolder => Path.Combine(DataRoot, "RecipeApi");

    /// <summary>Setup's own: its journal, its rollback folder, its logs and its copy of itself.</summary>
    public string SetupFolder => Path.Combine(DataRoot, "Setup");

    public string JournalFile => Path.Combine(SetupFolder, "journal.jsonl");

    public string RollbackFolder => Path.Combine(SetupFolder, "Rollback");

    public string LogsFolder => Path.Combine(SetupFolder, "Logs");

    /// <summary>HKEY_LOCAL_MACHINE's key for the install's settings: the database's name, and the like.</summary>
    public string RegistryKey => $@"Software\{Name}";

    public string UninstallKey => $@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{Name}";

    /// <summary>The Recipe API's firewall rule, named as the MSI named it.</summary>
    public string FirewallRule => $"{DisplayName} Recipe API";

    /// <summary>The task that rolls an unfinished install back as Windows starts, as SYSTEM.</summary>
    public string RecoveryTask => $"{Name} setup recovery";

    /// <summary>Held while setup runs, so a second setup waits rather than both changing the PC.</summary>
    public string MutexName => $@"Global\{Name}-Setup";

    /// <summary>The app's executable once installed.</summary>
    public string AppExe => Path.Combine(InstallFolder, "TinapayanRMS.Maui.exe");

    /// <summary>The Recipe API's executable once installed.</summary>
    public string RecipeApiExe => Path.Combine(InstallFolder, "RecipeApi", "TinapayanRMS.RecipeApi.exe");
}
