namespace TinapayanMMS.Client.Connection;

/// <summary>
/// Which MMS Server the app talks to (docs/adr/0002): its address, from the install's installation.ini or the developer's
/// appsettings.json, and the certificate fingerprint the install pinned, if it did (docs/adr/0003).
/// </summary>
public sealed record ServerOptions(Uri Address, string? PinnedFingerprint = null)
{
    public const string DefaultAddress = "https://localhost:5292";

    /// <summary>What the screens call the server: its PC's name.</summary>
    public string Name => Address.Host;
}
