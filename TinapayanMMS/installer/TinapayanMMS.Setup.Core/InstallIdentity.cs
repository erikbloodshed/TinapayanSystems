namespace TinapayanMMS.Setup.Core;

/// <summary>
/// Every name an install of TinapayanMMS takes on a PC (docs/adr/0031): its folders, registry key, Apps &amp; features entry,
/// service, firewall rules, database, ports, and setup's own journal and task. <see cref="Shop"/> is the one the shop's
/// PCs have; <see cref="ForTest"/> is a test copy of the server a developer installs beside it, which can't touch it.
/// The PostgreSQL install and its kept postgres password are the PC's, whichever install uses them.
/// </summary>
public sealed record InstallIdentity
{
    private InstallIdentity(string name, string displayName, string serviceName, int port, string database)
    {
        Name = name;
        DisplayName = displayName;
        ServiceName = serviceName;
        Port = port;
        Database = database;
    }

    /// <summary>The shop's TinapayanMMS: Program Files\TinapayanMMS, the service TinapayanMMSServer on port 5292.</summary>
    public static InstallIdentity Shop { get; } = new("TinapayanMMS", "TinapayanMMS", "TinapayanMMSServer", 5292, "tinapayanmms");

    /// <summary>The port a test copy of the server listens on: 5292 is the shop's, 5293 the window checks' scratch server.</summary>
    public const int TestPort = 5296;

    /// <summary>
    /// A test copy of the server, named <paramref name="name"/> (letters and digits): Program Files\TinapayanMMS-Test, the
    /// service TinapayanMMSServerTest on port 5296, the database and role tinapayanmms_setuptest.
    /// </summary>
    public static InstallIdentity ForTest(string name)
    {
        if (name.Length is 0 or > 20 || !name.All(char.IsAsciiLetterOrDigit))
        {
            throw new ArgumentException("A test copy's name is letters and digits, at most 20.", nameof(name));
        }

        return new InstallIdentity($"TinapayanMMS-{name}", $"TinapayanMMS ({name})", $"TinapayanMMSServer{name}", TestPort,
            $"tinapayanmms_setup{name.ToLowerInvariant()}");
    }

    /// <summary>The folder and key name: TinapayanMMS, or TinapayanMMS-Test.</summary>
    public string Name { get; }

    /// <summary>The name in Apps &amp; features and on the shortcuts.</summary>
    public string DisplayName { get; }

    public string ServiceName { get; }

    /// <summary>MMS Server's HTTPS port (TCP), and the port it answers setup's question on (UDP, docs/adr/0030).</summary>
    public int Port { get; }

    /// <summary>The shop's database in PostgreSQL (Setup-Database.ps1).</summary>
    public string Database { get; }

    /// <summary>
    /// The role MMS Server reaches its database as: the shop's tinapayanmms; a test copy's its own, named as its database,
    /// so nothing setup does to a test copy's role (made, given a new password, dropped) reaches the shop's MMS Server.
    /// </summary>
    public string Role => IsShop ? "tinapayanmms" : Database;

    public bool IsShop => Name == Shop.Name;

    public string InstallFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Name);

    /// <summary>The new version, beside the installed one until it's swapped in.</summary>
    public string StagedFolder => InstallFolder + ".new";

    /// <summary>The installed version, set aside while the new one is swapped in, until the install is done.</summary>
    public string AsideFolder => InstallFolder + ".rollback";

    public string DataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), Name);

    /// <summary>MMS Server's settings, password file and certificate (docs/plan/server.md).</summary>
    public string ServerDataFolder => Path.Combine(DataRoot, "Server");

    public string BackupsFolder => Path.Combine(DataRoot, "Backups");

    /// <summary>Setup's own: its journal, its rollback folder, its logs and its copy of itself.</summary>
    public string SetupFolder => Path.Combine(DataRoot, "Setup");

    public string JournalFile => Path.Combine(SetupFolder, "journal.jsonl");

    public string RollbackFolder => Path.Combine(SetupFolder, "Rollback");

    public string LogsFolder => Path.Combine(SetupFolder, "Logs");

    /// <summary>HKEY_LOCAL_MACHINE's key for the install's settings: the server's address and fingerprint, and the like.</summary>
    public string RegistryKey => $@"Software\{Name}";

    public string UninstallKey => $@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{Name}";

    /// <summary>The firewall rules' names: MMS Server's HTTPS (TCP) and setup's question (UDP).</summary>
    public string FirewallRule => $"{DisplayName} Server";

    public string DiscoveryFirewallRule => $"{DisplayName} Server (setup finding it)";

    /// <summary>The task that rolls an unfinished install back as Windows starts, as SYSTEM.</summary>
    public string RecoveryTask => $"{Name} setup recovery";

    /// <summary>Held while setup runs, so a second setup waits rather than both changing the PC.</summary>
    public string MutexName => $@"Global\{Name}-Setup";

    /// <summary>MMS Server's executable once installed.</summary>
    public string ServerExe => Path.Combine(InstallFolder, "Server", "TinapayanMMS.Server.exe");

    /// <summary>The app's executable once installed.</summary>
    public string AppExe => Path.Combine(InstallFolder, "TinapayanMMS.Maui.exe");
}
