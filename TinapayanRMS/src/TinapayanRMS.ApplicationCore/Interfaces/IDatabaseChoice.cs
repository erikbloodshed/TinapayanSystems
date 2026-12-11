namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>
/// Which database the app opens for this Windows user (Settings → Databases): the installed one, which the MSI named and
/// the Recipe API reads, unless the user opened another. The choice takes effect as the app starts again.
/// </summary>
public interface IDatabaseChoice
{
    /// <summary>The installed database: the MSI's, or appsettings.json's in a copy built from source.</summary>
    string Installed { get; }

    /// <summary>The database this run of the app has open.</summary>
    string Open { get; }

    /// <summary>
    /// Opens <paramref name="name"/> from the app's next start on; the installed database's name clears the choice, so the
    /// app follows the installed database again.
    /// </summary>
    void Choose(string name);
}
