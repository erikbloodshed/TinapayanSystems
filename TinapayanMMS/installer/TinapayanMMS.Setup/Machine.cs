namespace TinapayanMMS.Setup;

/// <summary>
/// What setup found on this PC before asking anything (docs/adr/0031): what every app's setup looks for
/// (<see cref="Tinapayan.Shared.Setup.Machine"/>), and which MMS Server's PC or workstation it is.
/// </summary>
public sealed record Machine : Tinapayan.Shared.Setup.Machine
{
    public Machine()
    {
    }

    /// <summary>The PC as every app's setup found it, to add MMS's own to.</summary>
    public Machine(Tinapayan.Shared.Setup.Machine found)
        : base(found)
    {
    }

    /// <summary>MMS Server's Windows service is on this PC, whatever installed it.</summary>
    public bool HasServer
    {
        get => HasApi;
        init => HasApi = value;
    }

    /// <summary>MMS Server is set up in PostgreSQL here (Setup-Server.ps1's ServerConfigured), so nothing is asked again.</summary>
    public bool ServerConfigured { get; init; }

    /// <summary>The server's address the app on this PC has (HKLM\Software\TinapayanMMS).</summary>
    public string? ServerAddress { get; init; }

    /// <summary>The certificate fingerprint the app on this PC trusts, if one was given.</summary>
    public string? ServerFingerprint { get; init; }

    /// <summary>This PC's name, which the other PCs reach MMS Server by.</summary>
    public string ComputerName { get; init; } = "";

    /// <summary>The role installed: the server's PC is the one with MMS Server's service.</summary>
    public PcRole InstalledRole => HasServer ? PcRole.Server : PcRole.Workstation;
}
