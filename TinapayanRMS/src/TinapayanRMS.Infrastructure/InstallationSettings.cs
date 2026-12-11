using Microsoft.Extensions.Configuration;
using Npgsql;

namespace TinapayanRMS.Infrastructure;

/// <summary>
/// What the MSI's Database page set for this PC, in an installation.ini it writes beside the app and beside the Recipe
/// API (installer/Package.wxs): the database's name, which goes over appsettings.json's. A copy built from source has no
/// such file, so the developer's, the tests' and the MCP server's databases are appsettings.json's as before. Added after
/// appsettings.json and before anything that should outrank it: the database this Windows user opened in Settings →
/// Databases (<see cref="AddDatabaseChoice"/>, the app only), then the app's environment variables.
/// </summary>
public static class InstallationSettings
{
    /// <summary>The file's name, beside each installed program.</summary>
    public const string FileName = "installation.ini";

    /// <summary>The database's name: [Database] Name= in the file, and in the user's choice.</summary>
    public const string DatabaseNameKey = "Database:Name";

    /// <summary>The installed database, the one the Recipe API reads: what the connection string named before the user's choice.</summary>
    public const string InstalledDatabaseKey = "Database:Installed";

    /// <summary>The file the user's choice is kept in, for <see cref="DatabaseChoiceFile"/> to write.</summary>
    public const string ChoiceFileKey = "Database:ChoiceFile";

    /// <summary>
    /// Adds <see cref="FileName"/> in <paramref name="folder"/>, when it's there, and puts the database name it holds into
    /// ConnectionStrings:Default, the rest of that connection string as it was.
    /// </summary>
    public static IConfigurationBuilder AddInstallationSettings(this IConfigurationBuilder config, string folder) =>
        config.AddDatabaseName(Path.Combine(folder, FileName));

    /// <summary>
    /// The database this Windows user opened in Settings → Databases, kept in <paramref name="choiceFile"/>, over the
    /// installed one; with no file, the installed one. Records the installed database's name
    /// (<see cref="InstalledDatabaseKey"/>) and the file (<see cref="ChoiceFileKey"/>) for the app's services.
    /// </summary>
    public static IConfigurationBuilder AddDatabaseChoice(this IConfigurationBuilder config, string choiceFile)
    {
        var installed = DatabaseOf(config.Build());
        config.AddInMemoryCollection([new(InstalledDatabaseKey, installed), new(ChoiceFileKey, choiceFile)]);
        return config.AddDatabaseName(choiceFile);
    }

    /// <summary>The database ConnectionStrings:Default names.</summary>
    public static string DatabaseOf(IConfiguration settings) =>
        new NpgsqlConnectionStringBuilder(settings.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.")).Database ?? string.Empty;

    /// <summary><paramref name="connectionString"/> to the database <paramref name="name"/>, quoted as Npgsql needs it.</summary>
    public static string WithDatabase(string connectionString, string name) =>
        new NpgsqlConnectionStringBuilder(connectionString) { Database = name.Trim() }.ConnectionString;

    /// <summary>
    /// The [Database] Name= in the .ini at <paramref name="path"/>, when it's there and not blank, put into
    /// ConnectionStrings:Default. Read from that file alone, so a later file with no name leaves an earlier one's.
    /// </summary>
    private static IConfigurationBuilder AddDatabaseName(this IConfigurationBuilder config, string path)
    {
        var name = File.Exists(path)
            ? new ConfigurationBuilder().AddIniFile(path, optional: true, reloadOnChange: false).Build()[DatabaseNameKey]
            : null;
        if (!string.IsNullOrWhiteSpace(name))
        {
            var connectionString = config.Build().GetConnectionString("Default")
                ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");
            config.AddInMemoryCollection([new("ConnectionStrings:Default", WithDatabase(connectionString, name))]);
        }

        return config;
    }
}
