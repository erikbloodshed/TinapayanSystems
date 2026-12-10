using System.Globalization;
using System.IO;
using System.Xml.Linq;
using TinapayanMMS.Setup.Core;
using WixToolset.BootstrapperApplicationApi;

namespace TinapayanMMS.Setup;

/// <summary>
/// What Burn found on this PC, as setup's state takes it (<see cref="Machine"/>): the bundle's searches
/// (installer/Bundle/Bundle.wxs), the packages' states, and their sizes in BootstrapperApplicationData.xml.
/// </summary>
internal static class MachineReader
{
    // The bundle's search variables (Bundle.wxs).
    public const string ServerServiceInstalled = "ServerServiceInstalled";
    public const string ServerConfigured = "ServerConfigured";
    public const string PostgresPasswordKept = "PostgresPasswordKept";
    public const string PostgresFolder = "PostgresFolder";
    public const string PostgresRegisteredPort = "PostgresRegisteredPort";
    public const string PostgresDataLeft = "PostgresDataLeft";
    public const string InstalledServerAddress = "InstalledServerAddress";
    public const string InstalledServerFingerprint = "InstalledServerFingerprint";

    public static Machine Read(IEngine engine, IReadOnlyDictionary<string, PackageState> packages, string? relatedMsiVersion, string? dataFile)
    {
        string? Text(string name) =>
            engine.ContainsVariable(name) && engine.GetVariableString(name) is { Length: > 0 } value ? value : null;
        bool Yes(string name) => Text(name) == "1";
        bool Present(string packageId) => packages.TryGetValue(packageId, out var state) && state == PackageState.Present;

        var setupVersion = engine.GetVariableVersion("WixBundleVersion");
        return new Machine
        {
            SetupVersion = setupVersion,
            InstalledVersion = Present(SetupPackages.TinapayanMMS) ? setupVersion : relatedMsiVersion,
            SetupInstalled = Yes("WixBundleInstalled"),
            HasServer = Yes(ServerServiceInstalled),
            ServerConfigured = Yes(ServerConfigured),
            PostgresPasswordKept = Yes(PostgresPasswordKept),
            PostgresFolder = Text(PostgresFolder),
            PostgresRegisteredPort = int.TryParse(Text(PostgresRegisteredPort), NumberStyles.None, CultureInfo.InvariantCulture, out var port) ? port : null,
            PostgresDataLeft = Yes(PostgresDataLeft),
            DotNetRuntime = Present(SetupPackages.DotNetRuntime),
            AspNetCoreRuntime = Present(SetupPackages.AspNetCoreRuntime),
            WebView2 = Present(SetupPackages.WebView2),
            ServerAddress = Text(InstalledServerAddress),
            ServerFingerprint = Text(InstalledServerFingerprint),
            ComputerName = Environment.MachineName,
            Packages = Sizes(dataFile),
        };
    }

    // Each package's payloads, added up: in setup's own container, or downloaded.
    private static Dictionary<string, PackageSize> Sizes(string? dataFile)
    {
        var sizes = new Dictionary<string, PackageSize>(StringComparer.Ordinal);
        if (dataFile is null || !File.Exists(dataFile))
        {
            return sizes;
        }

        foreach (var payload in XDocument.Load(dataFile).Descendants().Where(element => element.Name.LocalName == "WixPayloadProperties"))
        {
            var package = (string?)payload.Attribute("Package");
            if (package is null || !long.TryParse((string?)payload.Attribute("Size"), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes))
            {
                continue;
            }

            var included = !string.IsNullOrEmpty((string?)payload.Attribute("Container"));
            sizes[package] = sizes.TryGetValue(package, out var sum)
                ? new PackageSize(sum.Bytes + bytes, sum.Included && included)
                : new PackageSize(bytes, included);
        }

        return sizes;
    }
}
