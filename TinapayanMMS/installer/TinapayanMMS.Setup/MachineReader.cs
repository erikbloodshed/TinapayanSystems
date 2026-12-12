using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Windows;
using TinapayanMMS.Setup.Servers;

namespace TinapayanMMS.Setup;

/// <summary>
/// What's on this PC, read before setup asks anything (docs/adr/0031): what every app's setup reads, and what an earlier
/// setup or Setup-Server.ps1 left in the registry of MMS Server.
/// </summary>
public static class MachineReader
{
    public static Machine Read(InstallIdentity identity, string setupVersion, WindowsPorts ports)
    {
        using var machine = RegistryPlaces.Base(RegistryRoot.LocalMachine);
        using var settings = machine.OpenSubKey(identity.RegistryKey);
        return new Machine(Tinapayan.Shared.Setup.Windows.MachineReader.Read(identity, setupVersion, ports))
        {
            ServerConfigured = settings?.GetValue("ServerConfigured") is 1 or "1",
            DatabaseName = ServerSettings.DatabaseIn(identity),
            ServerAddress = settings?.GetValue("ServerAddress") as string,
            ServerFingerprint = settings?.GetValue("ServerFingerprint") as string,
            ComputerName = Environment.MachineName,
        };
    }
}
