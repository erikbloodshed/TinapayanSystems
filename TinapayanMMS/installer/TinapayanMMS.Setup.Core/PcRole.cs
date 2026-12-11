namespace TinapayanMMS.Setup.Core;

/// <summary>What the PC is to TinapayanMMS (docs/adr/0002, 0029): one PC in the shop holds MMS Server and the database.</summary>
public enum PcRole
{
    /// <summary>The app only, reaching MMS Server on another PC.</summary>
    Workstation,

    /// <summary>The app, MMS Server as a Windows service, and PostgreSQL 19 with the shop's database.</summary>
    Server,
}
