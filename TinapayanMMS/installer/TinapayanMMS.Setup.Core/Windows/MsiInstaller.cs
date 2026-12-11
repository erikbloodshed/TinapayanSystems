using System.Runtime.InteropServices;

namespace TinapayanMMS.Setup.Core.Windows;

/// <summary>
/// Windows Installer, for the MSI an installer from before setup put on the PC (docs/adr/0031): read through msi.dll,
/// removed and put back through msiexec, with nothing to ask (/qn), and never a restart of its own (/norestart).
/// </summary>
public sealed partial class MsiInstaller(IProgramRunner programs) : IWindowsInstaller
{
    /// <summary>TinapayanMMS's MSI's upgrade code (installer/Package.wxs), its for good, whatever its version.</summary>
    public const string TinapayanMMSUpgradeCode = "{DA828E82-35A7-4A48-B7F7-9ED54684B7B9}";

    private const int InstallStateLocal = 3;

    private static string MsiExec => Path.Combine(Environment.SystemDirectory, "msiexec.exe");

    /// <summary>TinapayanMMS's MSI's features: the app, and MMS Server where it's the server's PC.</summary>
    private static readonly string[] Features = ["Client", "Server"];

    public unsafe MsiProduct? Installed(string upgradeCode)
    {
        var product = stackalloc char[39];
        if (MsiEnumRelatedProductsW(upgradeCode, 0, 0, product) != 0)
        {
            return null;
        }

        var code = new string(product);
        var installed = Features.Where(feature => MsiQueryFeatureStateW(code, feature) == InstallStateLocal).ToList();
        return new MsiProduct(code, Info(code, "VersionString") ?? "", Info(code, "LocalPackage"), installed);
    }

    public async Task UninstallAsync(string productCode, CancellationToken ct)
    {
        var result = await programs.RunAsync(MsiExec, ["/x", productCode, "/qn", "/norestart"], null, null, ct).ConfigureAwait(false);
        if (result.ExitCode is not (0 or 3010))
        {
            throw new InvalidOperationException($"Windows Installer couldn't remove TinapayanMMS's MSI ({productCode}): msiexec ended with {result.ExitCode}.");
        }
    }

    public async Task InstallAsync(string package, IReadOnlyList<string> features, IReadOnlyDictionary<string, string> properties, CancellationToken ct)
    {
        List<string> arguments = ["/i", package, "/qn", "/norestart", $"ADDLOCAL={string.Join(',', features)}"];
        arguments.AddRange(properties.Select(property => $"{property.Key}={property.Value}"));
        var result = await programs.RunAsync(MsiExec, arguments, null, null, ct).ConfigureAwait(false);
        if (result.ExitCode is not (0 or 3010))
        {
            throw new InvalidOperationException($"Windows Installer couldn't put back {package}: msiexec ended with {result.ExitCode}.");
        }
    }

    private static unsafe string? Info(string productCode, string property)
    {
        uint size = 0;
        var none = stackalloc char[1];
        MsiGetProductInfoW(productCode, property, none, ref size);
        var buffer = new char[size + 1];
        size++;
        fixed (char* value = buffer)
        {
            return MsiGetProductInfoW(productCode, property, value, ref size) == 0 ? new string(value, 0, (int)size) : null;
        }
    }

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint MsiEnumRelatedProductsW(string upgradeCode, uint reserved, uint productIndex, char* productBuffer);

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint MsiGetProductInfoW(string product, string property, char* value, ref uint size);

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MsiQueryFeatureStateW(string product, string feature);
}
