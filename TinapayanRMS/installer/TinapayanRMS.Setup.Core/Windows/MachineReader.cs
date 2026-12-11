using Microsoft.Win32;

namespace TinapayanRMS.Setup.Core.Windows;

/// <summary>
/// What's on this PC, read before setup asks anything (docs/adr/0023): TinapayanRMS as this setup or the MSI installed it,
/// the Recipe API's service and whether it's set up, the database installed, whether the Windows user installing has the
/// app's role's password, PostgreSQL 19, the .NET runtimes and WebView2.
/// </summary>
public static class MachineReader
{
    /// <summary>The value in the install's Apps &amp; features entry that says this setup made it.</summary>
    public const string SetupMarker = "TinapayanRMSSetup";

    /// <summary>The install's registry value with the database the app and the Recipe API open (the MSI's, and setup's).</summary>
    public const string DatabaseNameValue = "DatabaseName";

    private const string WebView2Client = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";

    /// <summary>Where setup keeps the postgres password: the PC's, whichever install uses PostgreSQL.</summary>
    public static string KeptPasswordFile { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), PostgresInstallRules.KeptFolder, PostgresInstallRules.KeptFile);

    public static Machine Read(InstallIdentity identity, string setupVersion, WindowsPorts ports)
    {
        using var machine = RegistryPlaces.Base(RegistryRoot.LocalMachine);
        using var user = RegistryPlaces.Base(RegistryRoot.CurrentUser);
        using var settings = machine.OpenSubKey(identity.RegistryKey);
        using var shop = machine.OpenSubKey(InstallIdentity.Shop.RegistryKey);
        using var uninstall = machine.OpenSubKey(identity.UninstallKey);
        using var postgres = machine.OpenSubKey(@"SOFTWARE\PostgreSQL\Installations\postgresql-x64-19");
        using var postgresService = machine.OpenSubKey(@"SOFTWARE\PostgreSQL\Services\postgresql-x64-19");

        var setupInstalled = uninstall?.GetValue(SetupMarker) is not null;
        var msi = identity.IsShop && !setupInstalled ? ports.Installer.Installed(MsiInstaller.TinapayanRMSUpgradeCode) : null;
        var postgresFolder = postgres?.GetValue("Base Directory") as string;
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return new Machine
        {
            SetupVersion = setupVersion,
            InstalledVersion = setupInstalled ? uninstall!.GetValue("DisplayVersion") as string : msi?.Version,
            SetupInstalled = setupInstalled,
            MsiProductCode = msi?.ProductCode,
            HasRecipeApi = ports.Services.Query(identity.ServiceName) is not null,
            RecipeApiConfigured = RecipeApiSettings.IsConfigured(identity.RecipeApiDataFolder),
            DatabaseName = settings?.GetValue(DatabaseNameValue) as string is { Length: > 0 } database ? database : null,
            RolePasswordKnown = AppRole.IsKnownIn(AppRole.UserPassFile),
            PostgresPasswordKept = IsOne(shop?.GetValue(PostgresInstallRules.KeptValue)) && File.Exists(KeptPasswordFile),
            PostgresFolder = postgresFolder is { Length: > 0 } && Directory.Exists(postgresFolder) ? postgresFolder : null,
            PostgresPort = PostgresPortRules.ListeningPort(DataFile(postgres, "postmaster.pid"), DataFile(postgres, "postgresql.auto.conf"),
                DataFile(postgres, "postgresql.conf"), PortOf(postgresService?.GetValue("Port"))),
            PostgresDataLeft = postgresFolder is null && Directory.Exists(Path.Combine(programFiles, "PostgreSQL", "19", "data")),
            DotNetRuntime = HasSharedFramework(programFiles, "Microsoft.NETCore.App"),
            AspNetCoreRuntime = HasSharedFramework(programFiles, "Microsoft.AspNetCore.App"),
            WebView2 = HasWebView2(machine, @"SOFTWARE\WOW6432Node\" + WebView2Client) || HasWebView2(user, @"Software\" + WebView2Client),
        };
    }

    // A file of PostgreSQL 19's data folder (its installation's Data Directory), or null where there's none or it can't be
    // read; read while the server may have it open.
    private static string? DataFile(RegistryKey? installation, string name)
    {
        if (installation?.GetValue("Data Directory") is not string { Length: > 0 } data)
        {
            return null;
        }

        try
        {
            using var file = new FileStream(Path.Combine(data, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(file);
            return reader.ReadToEnd();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsOne(object? value) => value is int number ? number == 1 : value is string text && text == "1";

    private static int? PortOf(object? value) => value switch
    {
        int port => port,
        string text when int.TryParse(text, out var port) => port,
        _ => null,
    };

    // .NET 11's runtime of that name, as its installer puts it: a version folder under Program Files\dotnet\shared.
    private static bool HasSharedFramework(string programFiles, string name)
    {
        var folder = Path.Combine(programFiles, "dotnet", "shared", name);
        return Directory.Exists(folder) && Directory.EnumerateDirectories(folder, "11.*").Any();
    }

    private static bool HasWebView2(RegistryKey root, string path)
    {
        using var key = root.OpenSubKey(path);
        return key?.GetValue("pv") is string version && version.Length > 0 && version != "0.0.0.0";
    }
}
