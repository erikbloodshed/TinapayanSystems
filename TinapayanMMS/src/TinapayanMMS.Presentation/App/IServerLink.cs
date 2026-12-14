namespace TinapayanMMS.Presentation.App;

/// <summary>
/// What the screens need of the app's line to MMS Server (docs/adr/0002) beyond the use cases: which server it is, trusting
/// its certificate (docs/adr/0003), and hearing that the server ended the sign-in. The app implements it over
/// TinapayanMMS.Client, which the screens' states don't reference.
/// </summary>
public interface IServerLink
{
    /// <summary>The server's PC, as the screens name it.</summary>
    string ServerName { get; }

    /// <summary>Where this PC reaches it, as https://office-pc:5292.</summary>
    string Address { get; }

    /// <summary>The fingerprint of the server's certificate this PC trusts (pinned at install, or trusted on its first connection); null for none yet.</summary>
    string? TrustedFingerprint { get; }

    /// <summary>Pins <paramref name="fingerprint"/> as the server's certificate on this PC.</summary>
    void Trust(string fingerprint);

    /// <summary>Raised, on whichever thread, when the server answered that the sign-in has ended.</summary>
    event Action? SessionEnded;
}
