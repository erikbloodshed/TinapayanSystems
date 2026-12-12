using Microsoft.Extensions.Configuration;
using Tinapayan.Shared.Postgres;

namespace TinapayanRMS.Infrastructure;

/// <summary>
/// The database this Windows user opened in Settings → Databases, over the installed one (InstallationSettings): the app's
/// alone, and before its environment variables.
/// </summary>
public static class DatabaseChoiceSettings
{
    /// <summary>The installed database, the one the Recipe API reads: what the connection string named before the user's choice.</summary>
    public const string InstalledDatabaseKey = "Database:Installed";

    /// <summary>The file the user's choice is kept in, for <see cref="DatabaseChoiceFile"/> to write.</summary>
    public const string ChoiceFileKey = "Database:ChoiceFile";

    /// <summary>
    /// The database this Windows user opened, kept in <paramref name="choiceFile"/> as installation.ini has it, over the
    /// installed one; with no file, the installed one. Records the installed database's name
    /// (<see cref="InstalledDatabaseKey"/>) and the file (<see cref="ChoiceFileKey"/>) for the app's services.
    /// </summary>
    public static IConfigurationBuilder AddDatabaseChoice(this IConfigurationBuilder config, string choiceFile)
    {
        var installed = InstallationSettings.DatabaseOf(config.Build());
        config.AddInMemoryCollection([new(InstalledDatabaseKey, installed), new(ChoiceFileKey, choiceFile)]);
        return config.AddDatabaseName(choiceFile);
    }
}
