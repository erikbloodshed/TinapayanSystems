namespace TinapayanMMS.Setup.Core;

/// <summary>
/// What setup found on this PC before asking anything (docs/adr/0029): Burn's searches (installer/Bundle/Bundle.wxs) and
/// what it detected of the packages, read without administrator rights.
/// </summary>
public sealed record Machine
{
    /// <summary>This setup's version, 1.0.&lt;commits&gt;.</summary>
    public string SetupVersion { get; init; } = "1.0.0";

    /// <summary>TinapayanMMS's version installed, by a setup or by the MSI alone, or null when it isn't installed.</summary>
    public string? InstalledVersion { get; init; }

    /// <summary>This setup is the one installed: run again, or from Apps &amp; features' Change.</summary>
    public bool SetupInstalled { get; init; }

    /// <summary>MMS Server's Windows service is on this PC, whatever installed it.</summary>
    public bool HasServer { get; init; }

    /// <summary>MMS Server is set up in PostgreSQL here (Setup-Server.ps1's ServerConfigured), so nothing is asked again.</summary>
    public bool ServerConfigured { get; init; }

    /// <summary>The postgres account's password is kept on this PC (PostgresPasswordKept), by setup or Setup-Server.ps1.</summary>
    public bool PostgresPasswordKept { get; init; }

    /// <summary>PostgreSQL 19's folder, or null when it isn't installed.</summary>
    public string? PostgresFolder { get; init; }

    /// <summary>The port PostgreSQL 19's installation says it listens on.</summary>
    public int? PostgresRegisteredPort { get; init; }

    /// <summary>PostgreSQL 19 isn't installed, but a data folder an uninstall left is: its old password still holds.</summary>
    public bool PostgresDataLeft { get; init; }

    public bool DotNetRuntime { get; init; }

    public bool AspNetCoreRuntime { get; init; }

    public bool WebView2 { get; init; }

    /// <summary>The server's address the app on this PC has (HKLM\Software\TinapayanMMS).</summary>
    public string? ServerAddress { get; init; }

    /// <summary>The certificate fingerprint the app on this PC trusts, if one was given.</summary>
    public string? ServerFingerprint { get; init; }

    /// <summary>This PC's name, which the other PCs reach MMS Server by.</summary>
    public string ComputerName { get; init; } = "";

    /// <summary>The packages setup carries or downloads, by their id in the bundle (<see cref="SetupPackages"/>).</summary>
    public IReadOnlyDictionary<string, PackageSize> Packages { get; init; } = new Dictionary<string, PackageSize>();

    public bool PostgresInstalled => PostgresFolder is { Length: > 0 };

    /// <summary>The role installed: the server's PC is the one with MMS Server's service.</summary>
    public PcRole InstalledRole => HasServer ? PcRole.Server : PcRole.Workstation;

    /// <summary>How the version installed compares with this setup's: below 0 older, 0 the same, above 0 newer.</summary>
    public int InstalledComparedWithSetup() =>
        InstalledVersion is { } installed && Version.TryParse(installed, out var mine) && Version.TryParse(SetupVersion, out var setup)
            ? mine.CompareTo(setup)
            : -1;
}

/// <summary>A package's size, and whether setup carries it or downloads it.</summary>
public sealed record PackageSize(long Bytes, bool Included);
