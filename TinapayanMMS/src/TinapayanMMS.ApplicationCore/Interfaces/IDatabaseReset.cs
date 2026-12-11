namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>
/// A master reset's work in the database (docs/adr/0028): everything emptied as on the day MMS was installed, but the
/// account of the administrator who asked and the sign-in they asked from.
/// </summary>
public interface IDatabaseReset
{
    /// <summary>
    /// Empties every table in one transaction but the user <paramref name="keptUserId"/>, their rights and the session
    /// <paramref name="keptSessionId"/>, then puts back what a new database starts with (the Warehouse).
    /// </summary>
    Task ResetAsync(int keptUserId, long keptSessionId, CancellationToken cancellationToken);
}
