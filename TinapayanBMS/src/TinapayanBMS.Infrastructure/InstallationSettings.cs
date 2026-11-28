using Microsoft.Extensions.Configuration;
using Npgsql;

namespace TinapayanBMS.Infrastructure;

/// <summary>
/// What the MSI's Database page set for this PC, in an installation.ini it writes beside the app: the database's name,
/// and, for a PC that runs against the database on another (several PCs on one database, scripts/Setup-Network.ps1 -Client),
/// the server it's on. Each goes over appsettings.json's. A copy built from source has no such file, so the developer's
/// and the tests' databases are appsettings.json's as before. Added after appsettings.json and before anything that should
/// outrank it (the app's environment variables). TinapayanRMS's, with the server added.
/// </summary>
public static class InstallationSettings
{
    /// <summary>The file's name, beside the installed app.</summary>
    public const string FileName = "installation.ini";

    /// <summary>The database's name: [Database] Name= in the file.</summary>
    public const string DatabaseNameKey = "Database:Name";

    /// <summary>The PC the database is on, by name or address: [Database] Server= in the file.</summary>
    public const string ServerKey = "Database:Server";

    /// <summary>
    /// Adds <see cref="FileName"/> in <paramref name="folder"/>, when it's there, and puts the database name and server it
    /// holds into ConnectionStrings:Default, the rest of that connection string as it was.
    /// </summary>
    public static IConfigurationBuilder AddInstallationSettings(this IConfigurationBuilder config, string folder)
    {
        config.AddIniFile(Path.Combine(folder, FileName), optional: true, reloadOnChange: false);

        var settings = config.Build();
        var name = settings[DatabaseNameKey];
        var server = settings[ServerKey];
        if (!string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(server))
        {
            var connectionString = settings.GetConnectionString("Default")
                ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");
            config.AddInMemoryCollection([new("ConnectionStrings:Default", With(connectionString, name, server))]);
        }

        return config;
    }

    /// <summary>
    /// <paramref name="connectionString"/> to the database <paramref name="name"/> on <paramref name="server"/>, each only
    /// when given, quoted as Npgsql needs it.
    /// </summary>
    public static string With(string connectionString, string? name, string? server)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (!string.IsNullOrWhiteSpace(name))
        {
            builder.Database = name.Trim();
        }

        if (!string.IsNullOrWhiteSpace(server))
        {
            builder.Host = server.Trim();
        }

        return builder.ConnectionString;
    }
}
