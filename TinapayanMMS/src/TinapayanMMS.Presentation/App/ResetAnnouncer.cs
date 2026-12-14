namespace TinapayanMMS.Presentation.App;

/// <summary>
/// That a master reset is done (docs/adr/0028), told to the window rather than to Settings → Master Reset, which may have been
/// left while the reset ran: the window loads its page afresh and says what was done. One per page the window loads.
/// </summary>
public sealed class ResetAnnouncer
{
    /// <summary>Raised with what to tell, on whichever thread finished the reset.</summary>
    public event Action<string>? Announced;

    public void Announce(string message) => Announced?.Invoke(message);
}
