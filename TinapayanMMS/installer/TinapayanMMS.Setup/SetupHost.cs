using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Reflection;
using Microsoft.Win32;
using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup;

/// <summary>What setup's window does on this PC for <see cref="SetupState"/>, as the user who ran setup.</summary>
internal sealed class SetupHost(Func<Machine> machine) : ISetupHost
{
    private const string NetworkListManager = "DCB00C01-570F-4A9B-8D69-199FDBA5723B";
    private const int ConnectedNetworks = 1;
    private const int PublicCategory = 0;

    public bool IsPortFree(int port) =>
        !IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(listener => listener.Port == port);

    // Windows' network list (INetworkListManager), late bound: a connected network whose category is Public.
    public bool OnPublicNetwork()
    {
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid(NetworkListManager));
            var manager = type is null ? null : Activator.CreateInstance(type);
            if (manager?.GetType().InvokeMember("GetNetworks", BindingFlags.InvokeMethod, null, manager, [ConnectedNetworks], CultureInfo.InvariantCulture) is not System.Collections.IEnumerable networks)
            {
                return false;
            }

            foreach (var network in networks)
            {
                if (network.GetType().InvokeMember("GetCategory", BindingFlags.InvokeMethod, null, network, null, CultureInfo.InvariantCulture) is int category && category == PublicCategory)
                {
                    return true;
                }
            }
        }
        catch (Exception problem) when (problem is System.Runtime.InteropServices.COMException or TargetInvocationException or MissingMethodException)
        {
            // No network list: nothing to warn of.
        }

        return false;
    }

    public string? OwnRolePassword()
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "postgresql", "pgpass.conf");
        if (!File.Exists(file))
        {
            return null;
        }

        var lines = File.ReadAllLines(file);
        return PostgresPortRules.ToTry(machine().PostgresRegisteredPort)
            .Select(port => PgPassRules.PasswordOf(lines, "localhost", port, "tinapayanmms", "tinapayanmms"))
            .FirstOrDefault(password => password is not null);
    }

    public string? InstalledServerFingerprint()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"Software\TinapayanMMS");
        return key?.GetValue("ServerCertificateFingerprint") as string;
    }

    public void OpenApp()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "TinapayanMMS");
        var app = Path.Combine(folder, "TinapayanMMS.Maui.exe");
        if (File.Exists(app))
        {
            Process.Start(new ProcessStartInfo(app) { UseShellExecute = true, WorkingDirectory = folder })?.Dispose();
        }
    }
}
