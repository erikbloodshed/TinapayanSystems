using Tinapayan.Shared.Setup;

namespace TinapayanMMS.Setup;

/// <summary>
/// TinapayanMMS as its setup installs it (docs/adr/0031, 0032): its names, and MMS Server's, which are the business's installs'
/// for good: a new one would leave the old behind on its PCs.
/// </summary>
public static class TinapayanMMSApp
{
    public static AppDescription Description { get; } = new()
    {
        Name = "TinapayanMMS",
        Accent = (136, 57, 239),
        About = "The raw-materials stores of Tinapayan Festival Bakeshoppe.",
        Exe = "TinapayanMMS.Maui.exe",
        Role = "tinapayanmms",
        Database = "tinapayan",
        Section = "mms",
        EarlierDatabase = "tinapayanmms",
        Keeps = "stock and purchases",
        MsiUpgradeCode = "{DA828E82-35A7-4A48-B7F7-9ED54684B7B9}",
        EarlierPasswordPlaces = ["TinapayanMMS", "TinapayanRMS"],

        // MMS Server: HTTPS on 5292 (TCP), and setup's question on the same port (UDP, docs/adr/0030). A test copy's is
        // 5296: 5293 is the window checks' scratch server.
        Service = new ServiceDescription
        {
            Title = "Server",
            ServiceName = "TinapayanMMSServer",
            Port = 5292,
            TestPort = 5296,
            Folder = "Server",
            Exe = "TinapayanMMS.Server.exe",
        },
    };

    /// <summary>The business's TinapayanMMS: Program Files\TinapayanMMS, the service TinapayanMMSServer on port 5292.</summary>
    public static InstallIdentity Live { get; } = InstallIdentity.Live(Description);

    /// <summary>
    /// A test copy of the server, named <paramref name="name"/> (letters and digits): Program Files\TinapayanMMS-Test, the
    /// service TinapayanMMSServerTest on port 5296, the role tinapayanmms_setuptest, and the database tinapayan_setuptest, which
    /// the other apps' test copies share with it as the business's do.
    /// </summary>
    public static InstallIdentity ForTest(string name) => InstallIdentity.ForTest(Description, name);

    extension(InstallIdentity identity)
    {
        /// <summary>
        /// The role MMS Server reaches its database as: the business's tinapayanmms; a test copy's its own, named as the
        /// database it had to itself before the apps shared one, so nothing setup does to a test copy's role (made, given a
        /// new password, dropped) reaches the business's.
        /// </summary>
        public string ServerRole => identity.IsLive ? identity.App.Role : identity.EarlierDatabase!;

        /// <summary>MMS Server's backups, each the whole of its data.</summary>
        public string BackupsFolder => Path.Combine(identity.DataRoot, "Backups");

        /// <summary>The firewall rule for setup's question on the business's other PCs (UDP, docs/adr/0030).</summary>
        public string DiscoveryFirewallRule => $"{identity.FirewallRule} (setup finding it)";
    }
}
